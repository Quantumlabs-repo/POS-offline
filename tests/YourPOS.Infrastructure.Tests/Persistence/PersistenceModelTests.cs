using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using YourPOS.Domain.Common;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Interceptors;
using YourPOS.Infrastructure.Persistence.Schema;

namespace YourPOS.Infrastructure.Tests.Persistence;

/// <summary>The EF model realizes the DATABASE.md physical schema (names, types, keys, FKs, indexes, tokens).</summary>
public sealed partial class PersistenceModelTests
{
    private static readonly IModel Model = OfflineContext.DesignTimeModel();

    private static readonly string[] RowVersionTables =
    [
        "products", "inventory_items", "cash_sessions", "application_settings",
        "users", "roles", "categories", "customers", "suppliers", "expense_categories",
    ];

    private static IEnumerable<IEntityType> Entities => Model.GetEntityTypes();

    [Fact]
    public void Every_table_is_in_schema_pos_and_matches_the_grants_matrix()
    {
        Entities.Select(entity => entity.GetSchema()).Distinct().ShouldBe(["pos"]);

        var matrix = GrantsMatrixTable().Matches(SqlArtifacts.Grants).Select(match => match.Groups[1].Value)
            .Where(table => table != "__EFMigrationsHistory").Order(StringComparer.Ordinal).ToList();
        matrix.Count.ShouldBe(29);
        Entities.Select(entity => entity.GetTableName()!).Order(StringComparer.Ordinal).ToList().ShouldBe(matrix);
    }

    [Fact]
    public void Migrations_use_the_pos_history_table_and_the_infrastructure_assembly()
    {
        using var context = OfflineContext.Create();
        var extension = context.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().Single();

        extension.MigrationsHistoryTableName.ShouldBe("__EFMigrationsHistory");
        extension.MigrationsHistoryTableSchema.ShouldBe("pos");
        extension.MigrationsAssembly.ShouldBe(typeof(PosDbContext).Assembly.GetName().Name);
        Model.GetPostgresExtensions().ShouldContain(extension => extension.Name == "pg_trgm" && extension.Schema == "ext");
    }

    [Fact]
    public void Value_types_map_to_fixed_precision_columns_and_nothing_is_floating_point()
    {
        var expected = new Dictionary<Type, string>
        {
            [typeof(Money)] = "numeric(19,4)",
            [typeof(Quantity)] = "numeric(18,3)",
            [typeof(Percentage)] = "numeric(7,4)",
        };

        var properties = Entities.SelectMany(entity => entity.GetProperties()).ToList();
        foreach (var property in properties)
        {
            var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            var columnType = property.GetColumnType();
            if (expected.TryGetValue(clrType, out var numeric))
            {
                columnType.ShouldBe(numeric, $"{property.DeclaringType.DisplayName()}.{property.Name}");
            }

            clrType.ShouldNotBeOneOf(typeof(float), typeof(double), typeof(decimal));
            columnType.ShouldNotBeOneOf("real", "double precision", "money", "float4", "float8");
        }

        properties.Count(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(Money)).ShouldBe(28);
    }

    [Fact]
    public void Xmin_concurrency_tokens_are_mapped_on_the_DATABASE_2_7_tables()
    {
        var withToken = Entities
            .Where(entity => entity.FindProperty("xmin") is { IsConcurrencyToken: true } property
                             && property.GetColumnType() == "xid"
                             && property.GetColumnName() == "xmin")
            .Select(entity => entity.GetTableName()!)
            .Order(StringComparer.Ordinal);

        withToken.ShouldBe(RowVersionTables.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_foreign_key_restricts_except_the_role_permission_cascade_and_the_barcode_aggregate()
    {
        foreach (var foreignKey in Entities.SelectMany(entity => entity.GetForeignKeys()))
        {
            var table = foreignKey.DeclaringEntityType.GetTableName();
            var expected = table switch
            {
                "role_permissions" when foreignKey.PrincipalEntityType.GetTableName() == "roles" => DeleteBehavior.Cascade,
                "barcodes" => DeleteBehavior.ClientCascade,
                _ => DeleteBehavior.Restrict,
            };
            foreignKey.DeleteBehavior.ShouldBe(expected, foreignKey.GetConstraintName());
        }
    }

    [Fact]
    public void Foreign_key_names_follow_the_convention_and_every_fk_column_is_indexed()
    {
        foreach (var foreignKey in Entities.SelectMany(entity => entity.GetForeignKeys()))
        {
            var entity = foreignKey.DeclaringEntityType;
            var table = entity.GetTableName()!;
            var column = foreignKey.Properties.Single().GetColumnName();
            foreignKey.GetConstraintName().ShouldBe($"fk_{table}_{foreignKey.PrincipalEntityType.GetTableName()}_{column}");

            var leadingColumns = entity.GetIndexes().Select(index => index.Properties[0])
                .Concat([entity.FindPrimaryKey()!.Properties[0]]);
            leadingColumns.ShouldContain(foreignKey.Properties[0], $"{table}.{column} is not the leading column of an index");
        }
    }

    [Fact]
    public void Keys_indexes_and_checks_carry_explicit_convention_names()
    {
        foreach (var entity in Entities)
        {
            var table = entity.GetTableName()!;
            entity.FindPrimaryKey()!.GetName().ShouldBe($"pk_{table}");

            foreach (var index in entity.GetIndexes())
            {
                var name = index.GetDatabaseName()!;
                name.ShouldStartWith(index.IsUnique ? $"ux_{table}_" : $"ix_{table}_");
                name.Length.ShouldBeLessThanOrEqualTo(63);
            }

            foreach (var check in entity.GetCheckConstraints())
            {
                check.Name!.ShouldStartWith($"ck_{table}_");
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                foreignKey.GetConstraintName()!.Length.ShouldBeLessThanOrEqualTo(63);
            }
        }
    }

    [Fact]
    public void Enum_columns_are_text_with_a_check_listing_exactly_the_domain_codes()
    {
        var enumProperties = Entities.SelectMany(entity => entity.GetProperties()
            .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType).IsEnum)

            // An enum foreign key (document_number_retirements.document_type) is constrained by its principal's CHECK.
            .Where(property => !property.IsForeignKey())
            .Select(property => (Entity: entity, Property: property))).ToList();

        enumProperties.Count.ShouldBe(11);
        foreach (var (entity, property) in enumProperties)
        {
            property.GetColumnType().ShouldBe("text");
            var column = property.GetColumnName();
            var codes = (IEnumerable<string>)typeof(EnumCode).GetMethod(nameof(EnumCode.AllCodes))!
                .MakeGenericMethod(property.ClrType).Invoke(null, null)!;
            var inList = $"{column} IN ({string.Join(", ", codes.Select(code => $"'{code}'"))})";
            entity.GetCheckConstraints().ShouldContain(check => check.Sql == inList, $"{entity.GetTableName()}.{column}");
        }
    }

    [Fact]
    public void Primary_keys_are_never_database_generated()
    {
        foreach (var key in Entities.Select(entity => entity.FindPrimaryKey()!))
        {
            foreach (var property in key.Properties)
            {
                property.ValueGenerated.ShouldBe(ValueGenerated.Never, $"{key.DeclaringEntityType.GetTableName()}.{property.GetColumnName()}");
            }
        }
    }

    [Fact]
    public void Generated_columns_and_identity_follow_the_schema()
    {
        var seq = Model.FindEntityType(typeof(Domain.Inventory.StockMovement))!.FindProperty(nameof(Domain.Inventory.StockMovement.Seq))!;
        seq.GetValueGenerationStrategy().ShouldBe(Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);
        seq.GetBeforeSaveBehavior().ShouldBe(PropertySaveBehavior.Ignore);

        var difference = Model.FindEntityType(typeof(Domain.Cash.CashSession))!.FindProperty(nameof(Domain.Cash.CashSession.DifferenceAmount))!;
        difference.GetComputedColumnSql().ShouldBe("counted_amount - expected_amount");
        difference.GetIsStored().ShouldBe(true);
    }

    [Fact]
    public void Columns_with_schema_defaults_are_always_written_by_the_application()
    {
        var defaulted = Entities.SelectMany(entity => entity.GetProperties())
            .Where(property => property.FindAnnotation(RelationalAnnotationNames.DefaultValue) is not null).ToList();

        defaulted.Count.ShouldBeGreaterThanOrEqualTo(15);
        defaulted.ShouldAllBe(property => property.ValueGenerated == ValueGenerated.Never);
        Entities.SelectMany(entity => entity.GetProperties()).ShouldAllBe(property => property.GetDefaultValueSql() == null);
    }

    [Fact]
    public void Trigram_indexes_use_gin_with_the_schema_qualified_operator_class()
    {
        var trigram = Entities.SelectMany(entity => entity.GetIndexes())
            .Where(index => index.GetDatabaseName()!.EndsWith("_trgm", StringComparison.Ordinal)).ToList();

        trigram.Select(index => index.GetDatabaseName()).Order(StringComparer.Ordinal)
            .ShouldBe(["ix_customers_search_name_trgm", "ix_products_search_name_trgm", "ix_products_sku_trgm"]);
        trigram.ShouldAllBe(index => index.GetMethod() == "gin" && index.GetOperators()!.Single() == "ext.gin_trgm_ops");
    }

    [Fact]
    public void Customer_phone_digits_are_checked_and_indexed_for_prefix_search()
    {
        var customer = Entities.Single(entity => entity.GetTableName() == "customers");
        var digits = customer.FindProperty("PhoneDigits").ShouldNotBeNull();
        digits.GetColumnName().ShouldBe("phone_digits");
        digits.IsNullable.ShouldBeTrue();

        var index = customer.GetIndexes().Single(candidate => candidate.Properties.Contains(digits));
        index.GetDatabaseName().ShouldBe("ix_customers_phone_digits");
        index.GetMethod().ShouldBeNull("plain btree");
        index.GetOperators().ShouldBe(["text_pattern_ops"]);
        customer.GetIndexes().ShouldNotContain(candidate => candidate.Properties.Any(property => property.Name == "Phone"));

        customer.GetCheckConstraints().Select(check => check.Name).Order(StringComparer.Ordinal)
            .ShouldBe(["ck_customers_phone_digits_format", "ck_customers_phone_digits_requires_phone"]);
    }

    [Fact]
    public void Jsonb_is_used_only_for_the_three_documented_columns()
    {
        Entities.SelectMany(entity => entity.GetProperties().Where(property => property.GetColumnType() == "jsonb")
                .Select(property => $"{entity.GetTableName()}.{property.GetColumnName()}"))
            .Order(StringComparer.Ordinal)
            .ShouldBe(["application_settings.value", "audit_logs.metadata", "checkout_drafts.payload"]);
    }

    [Fact]
    public void Every_mapped_entity_type_is_classified_by_the_immutability_interceptor()
        => Entities.Select(entity => entity.ClrType).Order(TypeNameComparer.Instance)
            .ShouldBe(ImmutableEntityInterceptor.Classification.Keys.Order(TypeNameComparer.Instance));

    [Fact]
    public void Sensitive_data_logging_and_retries_are_never_enabled()
    {
        using var context = OfflineContext.Create();
        var core = context.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!;
        core.IsSensitiveDataLoggingEnabled.ShouldBeFalse();
        core.DetailedErrorsEnabled.ShouldBeFalse();
        context.Database.CreateExecutionStrategy().RetriesOnFailure.ShouldBeFalse();
    }

    [GeneratedRegex(@"^\s+\('([A-Za-z_]+)',\s+'", RegexOptions.Multiline)]
    private static partial Regex GrantsMatrixTable();

    private sealed class TypeNameComparer : IComparer<Type>
    {
        public static readonly TypeNameComparer Instance = new();

        public int Compare(Type? x, Type? y) => string.CompareOrdinal(x?.FullName, y?.FullName);
    }
}
