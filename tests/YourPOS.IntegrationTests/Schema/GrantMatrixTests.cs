using YourPOS.Infrastructure.Persistence.Schema;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>
/// The CI privilege-drift test (DATABASE.md §5, §13, §13.1; D10, R6, R7): after migrations + routines.sql + grants.sql
/// the effective privileges of yourpos_app equal the §5 matrix exactly. The expected matrix is written here
/// independently of grants.sql, from the document.
/// </summary>
public sealed class GrantMatrixTests(PostgresFixture postgres)
{
    private const string Read = "SELECT";
    private const string AppendOnly = "INSERT,SELECT";
    private const string Mutable = "INSERT,SELECT,UPDATE";
    private const string FullDml = "DELETE,INSERT,SELECT,UPDATE";

    /// <summary>DATABASE.md §5: table → table-level privileges of yourpos_app (sorted, comma-separated).</summary>
    public static readonly IReadOnlyDictionary<string, string> TablePrivileges = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sales"] = AppendOnly,
        ["sale_items"] = AppendOnly,
        ["payments"] = AppendOnly,
        ["returns"] = AppendOnly,
        ["return_items"] = AppendOnly,
        ["purchases"] = AppendOnly,
        ["purchase_items"] = AppendOnly,
        ["stock_movements"] = AppendOnly,
        ["cash_movements"] = AppendOnly,
        ["audit_logs"] = AppendOnly,
        ["expenses"] = AppendOnly,
        ["document_counters"] = Read,
        ["permissions"] = Read,
        ["document_number_retirements"] = Read,
        ["__EFMigrationsHistory"] = Read,
        ["barcodes"] = FullDml,
        ["role_permissions"] = FullDml,
        ["checkout_drafts"] = FullDml,
        ["categories"] = Mutable,
        ["products"] = Mutable,
        ["inventory_items"] = Mutable,
        ["customers"] = Mutable,
        ["suppliers"] = Mutable,
        ["expense_categories"] = Mutable,
        ["users"] = Mutable,
        ["owner_recovery"] = Mutable,
        ["roles"] = Mutable,
        ["cash_sessions"] = Mutable,
        ["application_settings"] = Mutable,
        ["license_information"] = Mutable,
    };

    /// <summary>Column-level grants beyond the table-level ones (the only two in V1).</summary>
    public static readonly IReadOnlyList<string> ColumnPrivileges =
    [
        "document_counters.next_number:UPDATE",
        "expenses.void_reason:UPDATE",
        "expenses.voided_at:UPDATE",
        "expenses.voided_by_user_id:UPDATE",
    ];

    [Fact]
    public void Matrix_covers_every_planned_table()
        => TablePrivileges.Keys.ShouldBe(SchemaModelTests.PosTables, ignoreOrder: true);

    [Fact]
    public async Task App_table_privileges_equal_the_matrix()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        var actual = await owner.ListAsync<string, string>("""
            SELECT c.relname::text, string_agg(acl.privilege_type, ',' ORDER BY acl.privilege_type)
            FROM pg_class c
            CROSS JOIN LATERAL aclexplode(c.relacl) acl
            WHERE c.relnamespace = 'pos'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
              AND acl.grantee = 'yourpos_app'::regrole
            GROUP BY c.relname
            """);

        actual.ToDictionary(row => row.Item1, row => row.Item2).ShouldBe(TablePrivileges, ignoreOrder: true);
    }

    [Fact]
    public async Task App_column_privileges_are_exactly_the_void_columns_and_next_number()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("""
            SELECT c.relname || '.' || a.attname || ':' || acl.privilege_type
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            CROSS JOIN LATERAL aclexplode(a.attacl) acl
            WHERE c.relnamespace = 'pos'::regnamespace AND acl.grantee = 'yourpos_app'::regrole
            ORDER BY 1
            """)).ShouldBe(ColumnPrivileges);

        // has_column_privilege agrees, and no other column of those tables is updatable.
        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("""
            SELECT table_name || '.' || column_name FROM information_schema.column_privileges
            WHERE grantee = 'yourpos_app' AND privilege_type = 'UPDATE' AND table_name IN ('expenses', 'document_counters')
            ORDER BY 1
            """)).ShouldBe(["document_counters.next_number", "expenses.void_reason", "expenses.voided_at", "expenses.voided_by_user_id"]);
    }

    [Fact]
    public async Task Nobody_but_the_owner_holds_TRUNCATE_REFERENCES_or_TRIGGER_and_backup_and_public_hold_nothing()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("""
            SELECT c.relname || ':' || acl.grantee::regrole::text || ':' || acl.privilege_type
            FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) acl
            WHERE c.relnamespace = 'pos'::regnamespace
              AND acl.grantee <> 'yourpos_owner'::regrole
              AND (acl.privilege_type IN ('TRUNCATE', 'REFERENCES', 'TRIGGER') OR acl.grantee <> 'yourpos_app'::regrole)
            """)).ShouldBeEmpty();

        await using var app = await db.OpenAppAsync();
        await app.ShouldBeDeniedAsync("TRUNCATE pos.checkout_drafts");
        await app.ShouldBeDeniedAsync("TRUNCATE pos.audit_logs");
    }

    [Fact]
    public async Task Database_schema_sequence_and_function_privileges_are_least_privilege()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ScalarAsync<bool>("SELECT has_database_privilege('yourpos_app', current_database(), 'CONNECT')")).ShouldBeTrue();
        (await owner.ScalarAsync<bool>("SELECT has_database_privilege('yourpos_backup', current_database(), 'CONNECT')")).ShouldBeTrue();
        (await owner.ScalarAsync<bool>("SELECT has_database_privilege('yourpos_app', current_database(), 'TEMP')")).ShouldBeFalse();
        (await owner.ScalarAsync<bool>("SELECT has_database_privilege('yourpos_app', current_database(), 'CREATE')")).ShouldBeFalse();
        (await owner.ScalarAsync<long>("""
            SELECT count(*) FROM pg_database d CROSS JOIN LATERAL aclexplode(d.datacl) acl
            WHERE d.datname = current_database() AND acl.grantee = 0
            """)).ShouldBe(0, "PUBLIC holds no database privilege");

        foreach (var schema in new[] { "pos", "ext" })
        {
            (await owner.ScalarAsync<bool>($"SELECT has_schema_privilege('yourpos_app', '{schema}', 'USAGE')")).ShouldBeTrue(schema);
            (await owner.ScalarAsync<bool>($"SELECT has_schema_privilege('yourpos_app', '{schema}', 'CREATE')")).ShouldBeFalse(schema);
        }

        (await owner.ScalarAsync<bool>("SELECT has_schema_privilege('yourpos_app', 'public', 'CREATE')")).ShouldBeFalse();

        (await owner.ListAsync<string>("""
            SELECT c.relname || ':' || string_agg(acl.privilege_type, ',' ORDER BY acl.privilege_type)
            FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) acl
            WHERE c.relnamespace = 'pos'::regnamespace AND c.relkind = 'S' AND acl.grantee = 'yourpos_app'::regrole
            GROUP BY c.relname
            """)).ShouldBe(["stock_movements_seq_seq:SELECT,USAGE"]);

        (await owner.ScalarAsync<long>("""
            SELECT count(*) FROM pg_proc p
            WHERE p.pronamespace = 'pos'::regnamespace AND has_function_privilege('yourpos_app', p.oid, 'EXECUTE')
            """)).ShouldBe(0);

        await using var app = await db.OpenAppAsync();
        await app.ShouldBeDeniedAsync("CREATE TABLE pos.app_made (id int)");
        await app.ShouldBeDeniedAsync("CREATE TEMP TABLE app_temp (id int)");
    }

    [Fact]
    public async Task Role_attributes_match_the_role_model()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("""
            SELECT rolname || ':' || rolsuper::text || ':' || rolcreatedb::text || ':' || rolcreaterole::text || ':' || rolinherit::text || ':' || rolconnlimit
            FROM pg_roles WHERE rolname LIKE 'yourpos\_%' ORDER BY rolname
            """)).ShouldBe(["yourpos_app:false:false:false:false:10", "yourpos_backup:false:false:false:true:-1", "yourpos_owner:false:true:false:true:-1"]);
        (await owner.ScalarAsync<bool>("SELECT pg_has_role('yourpos_backup', 'pg_read_all_data', 'MEMBER')")).ShouldBeTrue();
        (await owner.ScalarAsync<bool>("SELECT pg_has_role('yourpos_owner', 'pg_signal_backend', 'MEMBER')")).ShouldBeTrue();

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SHOW search_path")).ShouldBe("pos");
    }

    [Fact]
    public async Task Default_privileges_fail_closed_and_a_new_owner_table_is_select_only()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();

        (await owner.ListAsync<string>("""
            SELECT coalesce(d.defaclnamespace::regnamespace::text, '-') || ':' || d.defaclobjtype::text || ':' || acl.grantee::regrole::text || ':'
                   || string_agg(acl.privilege_type, ',' ORDER BY acl.privilege_type)
            FROM pg_default_acl d CROSS JOIN LATERAL aclexplode(d.defaclacl) acl
            WHERE d.defaclrole = 'yourpos_owner'::regrole AND acl.grantee <> 'yourpos_owner'::regrole
            GROUP BY d.defaclnamespace, d.defaclobjtype, acl.grantee
            ORDER BY 1
            """)).ShouldBe(["pos:S:yourpos_app:SELECT,USAGE", "pos:r:yourpos_app:SELECT"], ignoreOrder: true);

        await owner.ExecAsync("CREATE TABLE pos.zz_added_later (id int PRIMARY KEY)");
        (await owner.ScalarAsync<bool>("SELECT has_table_privilege('yourpos_app', 'pos.zz_added_later', 'SELECT')")).ShouldBeTrue();
        foreach (var privilege in new[] { "INSERT", "UPDATE", "DELETE", "TRUNCATE" })
        {
            (await owner.ScalarAsync<bool>($"SELECT has_table_privilege('yourpos_app', 'pos.zz_added_later', '{privilege}')")).ShouldBeFalse(privilege);
        }

        // grants.sql keeps an unclassified table SELECT-only and warns (the deployer surfaces the warning).
        var result = await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, TestContext.Current.CancellationToken);
        result.Notices.ShouldContain(notice => notice.StartsWith("WARNING", StringComparison.Ordinal) && notice.Contains("zz_added_later"));
        (await owner.ScalarAsync<bool>("SELECT has_table_privilege('yourpos_app', 'pos.zz_added_later', 'INSERT')")).ShouldBeFalse();
    }

    [Fact]
    public async Task App_role_is_refused_writes_outside_the_matrix()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        await app.ShouldBeDeniedAsync("INSERT INTO pos.permissions (code, description) VALUES ('rogue.code', 'x')");
        await app.ShouldBeDeniedAsync("UPDATE pos.document_counters SET prefix = 'X'");
        await app.ShouldBeDeniedAsync("INSERT INTO pos.document_counters (document_type, prefix, next_number) VALUES ('SALE', 'S', 1)");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.document_counters");
        await app.ShouldBeDeniedAsync("""DELETE FROM pos."__EFMigrationsHistory" """);
        await app.ShouldBeDeniedAsync("DELETE FROM pos.products");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.users");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.cash_sessions");
        await app.ShouldBeDeniedAsync("UPDATE pos.sales SET total = 0");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.audit_logs");
        await app.ShouldBeDeniedAsync("UPDATE pos.expenses SET amount = 1");
        await app.ShouldBeDeniedAsync("INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at) VALUES (gen_random_uuid(), 'SALE', 1, 1, 'RESTORE', now())");

        // Allowed: the one sanctioned counter UPDATE (column-level) and full DML on checkout_drafts.
        (await app.ExecAsync("UPDATE pos.document_counters SET next_number = next_number WHERE document_type = 'SALE'")).ShouldBe(1);
        (await app.ExecAsync("DELETE FROM pos.checkout_drafts")).ShouldBe(0);
    }
}
