using Npgsql;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Errors;
using YourPOS.Infrastructure.Persistence.Schema;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>
/// Owner ruling D16: every YourPOS database uses UTF8 with the PostgreSQL 17 builtin locale provider and locale C.UTF-8
/// (OS-independent code-point ordering and Unicode case mapping). Creation enforces it, clones inherit it and the
/// startup health check refuses any other provider or locale.
/// </summary>
public sealed class CollationTests(PostgresFixture postgres)
{
    private const string LocaleSql = """
        SELECT datlocprovider::text || '|' || coalesce(datlocale, '') || '|' || datcollate || '|' || datctype || '|'
               || pg_encoding_to_char(encoding)
        FROM pg_database WHERE datname = @name
        """;

    private const string Expected = "b|C.UTF-8|C.UTF-8|C.UTF-8|UTF8";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Template_clones_and_newly_provisioned_databases_use_builtin_C_UTF8()
    {
        await using var clone = await postgres.CreateDatabaseAsync();
        await using var provisioned = await postgres.CreateEmptyDatabaseAsync(bootstrapSchemas: true);
        await using var empty = await postgres.CreateEmptyDatabaseAsync(bootstrapSchemas: false);
        await using var superuser = await clone.OpenSuperuserAsync();

        foreach (var name in new[] { PostgresFixture.TemplateDatabase, clone.Name, provisioned.Name, empty.Name })
        {
            (await superuser.ScalarAsync<string>(LocaleSql, new { name })).ShouldBe(Expected, name);
        }
    }

    [Theory]
    [InlineData("LOCALE_PROVIDER libc LC_COLLATE 'C.UTF-8' LC_CTYPE 'C.UTF-8'")]
    [InlineData("LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8' LC_COLLATE 'C' LC_CTYPE 'C'")]
    public async Task Database_creation_refuses_an_existing_database_with_another_locale(string locale)
    {
        postgres.SkipIfUnavailable();
        var name = NewName();
        await CreateAsync(name, $"TEMPLATE template0 ENCODING 'UTF8' {locale}");
        try
        {
            // The provisioner skips CREATE DATABASE for an existing database; database-bootstrap.sql must then refuse it.
            var exception = await Should.ThrowAsync<PostgresException>(() => DatabaseProvisioner.ProvisionAsync(
                postgres.ConnectionString, name, postgres.Passwords, postgres.RolesBootstrapSql, postgres.DatabaseBootstrapSql, Ct));

            exception.SqlState.ShouldBe(PostgresErrorCodes.InvalidParameterValue);
            exception.MessageText.ShouldContain("C.UTF-8");
        }
        finally
        {
            await DropAsync(name);
        }
    }

    [Fact]
    public async Task The_deployed_template_clone_passes_the_collation_check()
    {
        await using var db = await postgres.CreateDatabaseAsync();

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.Healthy);
        report.Findings.ShouldNotContain(finding => finding.Check == DatabaseHealthCheckKind.Collation);
    }

    [Theory]
    [InlineData("LOCALE_PROVIDER libc LC_COLLATE 'C.UTF-8' LC_CTYPE 'C.UTF-8'", "c", "", "C.UTF-8")]
    [InlineData("LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C' LC_COLLATE 'C.UTF-8' LC_CTYPE 'C.UTF-8'", "b", "C", "C.UTF-8")]
    [InlineData("LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8' LC_COLLATE 'C' LC_CTYPE 'C'", "b", "C.UTF-8", "C")]
    public async Task A_fully_deployed_database_with_another_locale_is_a_configuration_failure(
        string locale, string provider, string datlocale, string ctype)
    {
        // Created and deployed exactly like production except for the locale (database-bootstrap.sql would refuse it, so
        // its two schema statements are issued directly): the collation must be the only finding.
        postgres.SkipIfUnavailable();
        var name = NewName();
        await CreateAsync(name, $"TEMPLATE template0 ENCODING 'UTF8' {locale}");
        await using var db = new TestDatabase(postgres, name);
        await using (var superuser = await db.OpenSuperuserAsync())
        {
            await superuser.ExecAsync($"""
                CREATE SCHEMA pos AUTHORIZATION {PostgresFixture.OwnerRole};
                CREATE SCHEMA ext AUTHORIZATION {PostgresFixture.OwnerRole};
                """);
        }

        await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
        var finding = report.Findings.Single();
        finding.Check.ShouldBe(DatabaseHealthCheckKind.Collation);
        finding.Severity.ShouldBe(DatabaseHealthSeverity.Failure);
        finding.Details!["localeProvider"].ShouldBe(provider);
        finding.Details["locale"].ShouldBe(datlocale);
        finding.Details["ctype"].ShouldBe(ctype);
        report.FailureCategory.ShouldBe(YourPOS.Application.Common.ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public async Task Ordering_is_by_code_point_and_case_mapping_is_unicode()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ListAsync<string>("SELECT v FROM unnest(ARRAY['ا', 'é', 'a', 'B', 'Z', 'b']) AS v ORDER BY v"))
            .ShouldBe(["B", "Z", "a", "b", "é", "ا"]);
        (await app.ScalarAsync<string>("SELECT lower('ÉCOLE Ä') || '|' || upper('école ä') || '|' || lower('أحمد')"))
            .ShouldBe("école ä|ÉCOLE Ä|أحمد");
    }

    [Fact]
    public async Task Arabic_text_produces_trigrams()
    {
        // Regression for the LC_CTYPE choice: under a C/POSIX ctype PostgreSQL 17's pg_trgm sees no Arabic letters.
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ScalarAsync<int>("SELECT cardinality(ext.show_trgm('قهوه'))")).ShouldBeGreaterThan(0);
        (await app.ScalarAsync<float>("SELECT ext.similarity('قهوة', 'قهوه')")).ShouldBeGreaterThan(0.3f);
    }

    [Fact]
    public async Task Case_insensitive_unique_names_fold_non_ascii_letters()
    {
        // lower() under builtin C.UTF-8 folds É/é; under builtin 'C' or libc 'C' it would not, and the duplicate would slip in.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await services.AddCategoryAsync("École");

        Sql.Translate(await Should.ThrowAsync<Exception>(() => services.AddCategoryAsync("ÉCOLE")))
            .Code.ShouldBe(PersistenceConflictCodes.DuplicateCategoryName);
    }

    [Fact]
    public async Task A_plain_btree_serves_prefix_like_under_this_collation()
    {
        // P2-2 finding: builtin C.UTF-8 sorts by code point, so the planner turns LIKE 'abc%' into a btree range on a
        // default-opclass index (under a libc en_US locale it cannot). phone_digits still uses text_pattern_ops (D17).
        await using var db = await postgres.CreateDatabaseAsync();
        await using var superuser = await db.OpenSuperuserAsync();
        await using var transaction = await superuser.BeginTransactionAsync(Ct);
        await superuser.ExecAsync("""
            CREATE TEMP TABLE probe (s text) ON COMMIT DROP;
            INSERT INTO probe SELECT lpad(g::text, 10, '0') FROM generate_series(1, 5000) AS g;
            CREATE INDEX ix_probe_s ON probe (s);
            ANALYZE probe;
            SET LOCAL enable_seqscan = off;
            """);

        var plan = string.Join('\n', await superuser.ListAsync<string>("EXPLAIN SELECT s FROM probe WHERE s LIKE '0000004%'"));

        plan.ShouldContain("ix_probe_s", Case.Sensitive, plan);
        plan.ShouldContain("(s >= '0000004'::text) AND (s < '0000005'::text)", Case.Sensitive, plan);
        await transaction.RollbackAsync(Ct);
    }

    private static string NewName() => "yourpos_loc_" + Guid.NewGuid().ToString("N")[..12];

    private async Task CreateAsync(string name, string storage)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);
        await connection.ExecAsync($"CREATE DATABASE \"{name}\" OWNER {PostgresFixture.OwnerRole} {storage}");
    }

    private async Task DropAsync(string name)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await connection.ExecAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
    }

    private static async Task<DatabaseHealthReport> CheckAsync(TestDatabase db)
    {
        var services = db.CreateServices();
        await using var scope = services.Scope();
        return await scope.Get<IDatabaseHealthCheck>().CheckAsync(Ct);
    }
}
