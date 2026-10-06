using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>The migrated schema matches the EF model and the Phase 2 table/routine lists (DATABASE.md §3, §13.2).</summary>
public sealed class SchemaModelTests(PostgresFixture postgres)
{
    /// <summary>Phase 2 plan, "Shared constants".</summary>
    public static readonly string[] PosTables =
    [
        "categories", "products", "barcodes", "inventory_items", "stock_movements", "customers", "suppliers", "sales",
        "sale_items", "payments", "checkout_drafts", "purchases", "purchase_items", "returns", "return_items",
        "expense_categories", "expenses", "users", "owner_recovery", "roles", "permissions", "role_permissions",
        "cash_sessions", "cash_movements", "audit_logs", "application_settings", "license_information",
        "document_counters", "document_number_retirements", "__EFMigrationsHistory",
    ];

    [Fact]
    public async Task Pos_contains_exactly_the_planned_tables_and_no_views_or_sequences_besides_identities()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("SELECT relname::text FROM pg_class WHERE relnamespace = 'pos'::regnamespace AND relkind IN ('r', 'p') ORDER BY 1"))
            .ShouldBe(PosTables.Order(StringComparer.Ordinal).ToList(), ignoreOrder: true);
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pg_class WHERE relnamespace = 'pos'::regnamespace AND relkind IN ('v', 'm', 'f')"))
            .ShouldBe(0);

        // No document-number sequences (U2): the only sequence is the stock_movements.seq identity (R13).
        (await owner.ListAsync<string>("""
            SELECT c.relname::text FROM pg_class c
            WHERE c.relnamespace = 'pos'::regnamespace AND c.relkind = 'S'
            """)).ShouldBe(["stock_movements_seq_seq"]);
        (await owner.ScalarAsync<string>("""
            SELECT attidentity::text FROM pg_attribute WHERE attrelid = 'pos.stock_movements'::regclass AND attname = 'seq'
            """)).ShouldBe("a");
    }

    /// <summary>
    /// Review A1: history must never disappear through a cascade, so every foreign key is ON DELETE RESTRICT (the
    /// model's ClientCascade on barcodes is client-side only) — except role_permissions, whose rows are part of their
    /// role (DATABASE.md §3.8).
    /// </summary>
    [Fact]
    public async Task Every_foreign_key_restricts_deletes_except_role_permissions_cascade()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        var foreignKeys = await owner.ListAsync<string, string>("""
            SELECT conname::text, confdeltype::text FROM pg_constraint
            WHERE connamespace = 'pos'::regnamespace AND contype = 'f'
            ORDER BY conname
            """);

        foreignKeys.Count.ShouldBeGreaterThan(20);
        foreignKeys.ShouldContain(("fk_role_permissions_roles_role_id", "c"));
        foreignKeys.ShouldContain(fk => fk.Item1 == "fk_barcodes_products_product_id");
        foreignKeys.Where(fk => fk.Item1 != "fk_role_permissions_roles_role_id" && fk.Item2 != "r")
            .Select(fk => $"{fk.Item1}={fk.Item2}")
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_mapped_table_and_column_exists_with_the_mapped_type_and_nullability()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var context = db.CreateOwnerContext();
        await using var owner = await db.OpenOwnerAsync();

        var columns = new Dictionary<(string Table, string Column), (string Type, bool NotNull)>();
        await using (var command = new Npgsql.NpgsqlCommand("""
            SELECT c.relname::text, a.attname::text, format_type(a.atttypid, a.atttypmod), a.attnotnull
            FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid
            WHERE c.relnamespace = 'pos'::regnamespace AND c.relkind = 'r' AND NOT a.attisdropped
            """, owner))
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                columns[(reader.GetString(0), reader.GetString(1))] = (reader.GetString(2), reader.GetBoolean(3));
            }
        }

        var problems = new List<string>();
        var mappedTables = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entity in context.Model.GetEntityTypes())
        {
            var table = entity.GetTableName().ShouldNotBeNull();
            entity.GetSchema().ShouldBe("pos");
            mappedTables.Add(table);
            var store = StoreObjectIdentifier.Table(table, "pos");
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(store).ShouldNotBeNull();
                if (!columns.TryGetValue((table, column), out var actual))
                {
                    problems.Add($"{table}.{column}: missing");
                    continue;
                }

                var expectedType = property.GetColumnType(store);
                if (!string.Equals(Normalize(expectedType), Normalize(actual.Type), StringComparison.Ordinal))
                {
                    problems.Add($"{table}.{column}: type {actual.Type}, model {expectedType}");
                }

                if (column != "xmin" && property.IsColumnNullable(store) == actual.NotNull)
                {
                    problems.Add($"{table}.{column}: NOT NULL {actual.NotNull}, model nullable {property.IsColumnNullable(store)}");
                }
            }
        }

        problems.ShouldBeEmpty();
        mappedTables.ShouldBe(PosTables.Where(table => table != "__EFMigrationsHistory"), ignoreOrder: true);

        // Every database column is mapped (no forgotten column the app would never write).
        var mappedColumns = context.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()
            .Select(property => (entity.GetTableName()!, property.GetColumnName(StoreObjectIdentifier.Table(entity.GetTableName()!, "pos"))!)))
            .ToHashSet();
        columns.Keys.Where(key => key.Table != "__EFMigrationsHistory" && key.Column is not ("tableoid" or "cmax" or "xmax" or "cmin" or "xmin" or "ctid"))
            .Where(key => !mappedColumns.Contains(key))
            .Select(key => $"{key.Table}.{key.Column}")
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Pos_routines_and_triggers_are_exactly_the_canonical_three()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("SELECT p.oid::regprocedure::text FROM pg_proc p WHERE p.pronamespace = 'pos'::regnamespace ORDER BY 1"))
            .ShouldBe(["pos.cash_sessions_guard()", "pos.expenses_void_once()", "pos.users_owner_invariant()"]);
        (await owner.ListAsync<string>("""
            SELECT c.relname || ':' || t.tgname FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
            WHERE c.relnamespace = 'pos'::regnamespace AND NOT t.tgisinternal ORDER BY 1
            """)).ShouldBe(["cash_sessions:trg_cash_sessions_guard", "expenses:trg_expenses_void_once", "users:trg_users_owner_invariant"]);
        (await owner.ScalarAsync<bool>("""
            SELECT bool_and(p.proowner = 'yourpos_owner'::regrole AND NOT p.prosecdef) FROM pg_proc p WHERE p.pronamespace = 'pos'::regnamespace
            """)).ShouldBeTrue();
        (await owner.ScalarAsync<bool>("""
            SELECT t.tgdeferrable AND t.tginitdeferred FROM pg_trigger t WHERE t.tgname = 'trg_users_owner_invariant'
            """)).ShouldBeTrue();
    }

    [Fact]
    public async Task Routines_sql_removes_a_foreign_routine_and_trigger()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();
        await owner.ExecAsync("""
            CREATE FUNCTION pos.rogue() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$;
            CREATE TRIGGER trg_rogue BEFORE INSERT ON pos.sales FOR EACH ROW EXECUTE FUNCTION pos.rogue();
            """);

        await Infrastructure.Persistence.Schema.DatabaseSchemaDeployer.ExecuteScriptAsync(owner, Infrastructure.Persistence.Schema.SqlArtifacts.Routines, TestContext.Current.CancellationToken);

        (await owner.ScalarAsync<long>("SELECT count(*) FROM pg_proc WHERE pronamespace = 'pos'::regnamespace")).ShouldBe(3);
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pg_trigger WHERE tgname = 'trg_rogue'")).ShouldBe(0);
    }

    [Fact]
    public async Task Named_unique_indexes_and_trigram_indexes_exist()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();
        var indexes = await owner.ListAsync<string>("SELECT indexname::text FROM pg_indexes WHERE schemaname = 'pos'");

        string[] expected =
        [
            "ux_categories_name_ci", "ux_products_sku_ci", "ux_suppliers_name_ci", "ux_expense_categories_name_ci",
            "ux_users_username_ci", "ux_roles_name_ci", "ux_purchases_supplier_id_invoice_ref", "ux_cash_sessions_single_open",
            "ux_barcodes_code", "ux_sales_sale_number", "ux_returns_return_number", "ux_purchases_purchase_number",
            "ux_stock_movements_seq", "ux_stock_movements_sale_item_id", "ux_stock_movements_purchase_item_id",
            "ux_stock_movements_return_item_id", "ux_cash_movements_expense_id_type", "ux_sale_items_sale_id_line_number",
            "ix_products_search_name_trgm", "ix_products_sku_trgm", "ix_customers_search_name_trgm", "ix_customers_phone_digits",
        ];
        expected.Where(name => !indexes.Contains(name)).ShouldBeEmpty();
        indexes.ShouldNotContain("ix_customers_phone", "D17 replaced the display-phone index with the digits index");

        // D17: prefix LIKE on the digits must not depend on the database collation.
        (await owner.ScalarAsync<string>("SELECT indexdef FROM pg_indexes WHERE schemaname = 'pos' AND indexname = 'ix_customers_phone_digits'"))
            .ShouldBe("CREATE INDEX ix_customers_phone_digits ON pos.customers USING btree (phone_digits text_pattern_ops)");

        (await owner.ListAsync<string>("""
            SELECT indexdef FROM pg_indexes WHERE schemaname = 'pos' AND indexname LIKE '%\_trgm' ORDER BY indexname
            """)).ShouldAllBe(definition => definition.Contains("USING gin") && definition.Contains("ext.gin_trgm_ops"));
    }

    private static string Normalize(string? type) => (type ?? string.Empty).ToLowerInvariant() switch
    {
        "timestamptz" => "timestamp with time zone",
        "int" or "int4" => "integer",
        "int8" => "bigint",
        "int2" => "smallint",
        "bool" => "boolean",
        var other => other,
    };
}
