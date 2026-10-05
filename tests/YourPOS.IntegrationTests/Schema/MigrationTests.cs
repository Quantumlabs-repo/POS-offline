using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence.Schema;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>
/// The deployment sequence (DATABASE.md §12, §15; Phase 2 decisions 7–9): migrations as yourpos_owner, then routines.sql
/// and grants.sql. Makes the guarantees WP4 verified by hand permanent.
/// </summary>
public sealed class MigrationTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Template_deployment_applied_every_migration_without_grant_warnings()
    {
        postgres.SkipIfUnavailable();
        var deployment = postgres.TemplateDeployment.ShouldNotBeNull();

        using var context = new Infrastructure.Persistence.PosDbContext(
            Infrastructure.Persistence.PosDbContextOptions.Create(postgres.ConnectionStringFor(PostgresFixture.TemplateDatabase, PostgresFixture.OwnerRole)));
        deployment.AppliedMigrations.ShouldBe(context.Database.GetMigrations().ToList());
        deployment.Notices.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deploy_on_an_empty_database_works_whether_or_not_the_schemas_pre_exist(bool bootstrapSchemas)
    {
        await using var db = await postgres.CreateEmptyDatabaseAsync(bootstrapSchemas);

        var result = await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);

        await using var context = db.CreateOwnerContext();
        result.AppliedMigrations.ShouldBe(context.Database.GetMigrations().ToList());
        result.Notices.ShouldBeEmpty();

        await using var owner = await db.OpenOwnerAsync();
        (await owner.ScalarAsync<string>("SELECT n.nspname::text FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace WHERE e.extname = 'pg_trgm'"))
            .ShouldBe("ext");
        (await owner.ListAsync<string>("SELECT nspname::text FROM pg_namespace WHERE nspname IN ('pos', 'ext') AND nspowner = 'yourpos_owner'::regrole ORDER BY 1"))
            .ShouldBe(["ext", "pos"]);
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pg_class WHERE relnamespace = 'pos'::regnamespace AND relkind = 'r' AND relowner <> 'yourpos_owner'::regrole"))
            .ShouldBe(0);

        await AssertHealthyAsync(db);
    }

    [Fact]
    public async Task Redeploying_a_current_database_is_a_no_op()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var before = await PrivilegeSnapshotAsync(db);

        var result = await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);

        result.AppliedMigrations.ShouldBeEmpty();
        result.Notices.ShouldBeEmpty();
        (await PrivilegeSnapshotAsync(db)).ShouldBe(before);
        await AssertHealthyAsync(db);
    }

    [Fact]
    public async Task The_idempotent_script_applied_twice_is_safe()
    {
        await using var db = await postgres.CreateEmptyDatabaseAsync(bootstrapSchemas: true);
        string script;
        await using (var context = db.CreateOwnerContext())
        {
            script = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        }

        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync(script);
            await owner.ExecAsync(script);
        }

        // The script is only the migrations; the deployer then finds nothing pending and runs routines + grants.
        var result = await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);
        result.AppliedMigrations.ShouldBeEmpty();
        result.Notices.ShouldBeEmpty();
        await AssertHealthyAsync(db);
    }

    [Fact]
    public async Task Migrations_go_down_to_zero_and_up_step_by_step()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var context = db.CreateOwnerContext())
        {
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(Migration.InitialDatabase, cancellationToken: Ct);
            (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldBeEmpty();
        }

        await using (var owner = await db.OpenOwnerAsync())
        {
            // Down() keeps schemas pos/ext and pg_trgm (they may pre-exist the migration); only the history table remains.
            (await owner.ListAsync<string>("SELECT relname::text FROM pg_class WHERE relnamespace = 'pos'::regnamespace AND relkind = 'r'"))
                .ShouldBe(["__EFMigrationsHistory"]);
            (await owner.ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_trgm')")).ShouldBeTrue();
        }

        await using (var context = db.CreateOwnerContext())
        {
            var migrator = context.GetService<IMigrator>();
            foreach (var migration in context.Database.GetMigrations())
            {
                await migrator.MigrateAsync(migration, cancellationToken: Ct);
                (await context.Database.GetAppliedMigrationsAsync(Ct)).ShouldContain(migration);
            }

            (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        }

        var result = await new DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);
        result.AppliedMigrations.ShouldBeEmpty();
        result.Notices.ShouldBeEmpty();
        await AssertHealthyAsync(db);
    }

    [Fact]
    public async Task Routines_and_grants_refuse_any_role_but_the_owner()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var superuser = await db.OpenSuperuserAsync();
        await using var app = await db.OpenAppAsync();

        foreach (var connection in new[] { superuser, app })
        {
            foreach (var script in new[] { SqlArtifacts.Routines, SqlArtifacts.Grants })
            {
                (await Should.ThrowAsync<PostgresException>(() => DatabaseSchemaDeployer.ExecuteScriptAsync(connection, script, Ct)))
                    .SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
            }
        }
    }

    [Fact]
    public async Task Grants_fail_when_a_matrix_table_is_missing()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();
        await owner.ExecAsync("DROP TABLE pos.license_information");

        (await Should.ThrowAsync<PostgresException>(() => DatabaseSchemaDeployer.ExecuteScriptAsync(owner, SqlArtifacts.Grants, Ct)))
            .SqlState.ShouldBe(PostgresErrorCodes.UndefinedTable);
    }

    private static async Task AssertHealthyAsync(TestDatabase db)
    {
        var services = db.CreateServices();
        await using var scope = services.Scope();
        var report = await scope.Get<IDatabaseHealthCheck>().CheckAsync(Ct);
        report.Status.ShouldBe(DatabaseHealthStatus.Healthy, string.Join(", ", report.Findings.Select(f => f.Check)));
        report.Findings.ShouldBeEmpty();
    }

    /// <summary>Every ACL in the database (tables, columns, schemas, sequences, default privileges) as one text.</summary>
    internal static async Task<List<string>> PrivilegeSnapshotAsync(TestDatabase db)
    {
        await using var owner = await db.OpenOwnerAsync();
        return await owner.ListAsync<string>("""
            SELECT 'rel ' || c.relname || ' ' || coalesce(c.relacl::text, '') FROM pg_class c WHERE c.relnamespace = 'pos'::regnamespace
            UNION ALL
            SELECT 'col ' || c.relname || '.' || a.attname || ' ' || a.attacl::text
              FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid
             WHERE c.relnamespace = 'pos'::regnamespace AND a.attacl IS NOT NULL
            UNION ALL
            SELECT 'nsp ' || nspname || ' ' || coalesce(nspacl::text, '') FROM pg_namespace WHERE nspname IN ('pos', 'ext', 'public')
            UNION ALL
            SELECT 'def ' || defaclobjtype::text || ' ' || defaclnamespace::regnamespace::text || ' ' || defaclacl::text FROM pg_default_acl
            UNION ALL
            SELECT 'fn ' || p.oid::regprocedure::text || ' ' || coalesce(p.proacl::text, '') FROM pg_proc p WHERE p.pronamespace = 'pos'::regnamespace
            ORDER BY 1
            """);
    }
}
