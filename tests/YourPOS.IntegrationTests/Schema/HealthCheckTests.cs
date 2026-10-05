using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>The DATABASE.md §14 startup checks against real databases.</summary>
public sealed class HealthCheckTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deployed_database_is_healthy_as_yourpos_app()
    {
        await using var db = await postgres.CreateDatabaseAsync();

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.Healthy);
        report.Findings.ShouldBeEmpty();
        report.PendingMigrations.ShouldBeEmpty();
        report.UnknownAppliedMigrations.ShouldBeEmpty();
        report.FailureCategory.ShouldBeNull();
    }

    [Fact]
    public async Task A_database_behind_the_shipped_migrations_reports_them_pending()
    {
        // An installed database (roles, grants, pg_trgm) whose schema version is older than the app's.
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""DELETE FROM pos."__EFMigrationsHistory" """);
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.MigrationsPending, Describe(report));
        report.PendingMigrations.ShouldNotBeEmpty();
        report.UnknownAppliedMigrations.ShouldBeEmpty();
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Migrations);
        report.FailureCategory.ShouldBeNull();
    }

    [Fact]
    public async Task A_probed_column_that_a_pending_migration_will_add_is_skipped_not_an_error()
    {
        // An older schema where a privilege-probed column does not exist yet: has_column_privilege would raise 42703 and
        // turn "migrations pending" into a privilege failure.
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""DELETE FROM pos."__EFMigrationsHistory" """);
            await owner.ExecAsync("ALTER TABLE pos.document_counters DROP COLUMN next_number CASCADE");
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.MigrationsPending, Describe(report));
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Migrations);
    }

    [Fact]
    public async Task A_never_deployed_database_is_a_configuration_failure()
    {
        // Before grants.sql the app role has no USAGE on schema pos. The catalog checks still run (they read system
        // catalogs only) and report the incomplete deployment as a privileges problem, not as a connection failure.
        await using var db = await postgres.CreateEmptyDatabaseAsync(bootstrapSchemas: true);

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure, Describe(report));
        report.Findings.ShouldContain(finding => finding.Check == DatabaseHealthCheckKind.Privileges);
        report.Findings.ShouldNotContain(finding => finding.Check == DatabaseHealthCheckKind.Connection);
        report.FailureCategory.ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Theory]
    [InlineData("DROP TRIGGER trg_cash_sessions_guard ON pos.cash_sessions", "trg_cash_sessions_guard")]
    [InlineData("DROP TRIGGER trg_expenses_void_once ON pos.expenses", "trg_expenses_void_once")]
    [InlineData("DROP TRIGGER trg_users_owner_invariant ON pos.users", "trg_users_owner_invariant")]
    [InlineData("ALTER TABLE pos.cash_sessions DISABLE TRIGGER trg_cash_sessions_guard", "trg_cash_sessions_guard")]
    public async Task A_missing_canonical_trigger_means_the_deployment_is_incomplete(string sabotage, string trigger)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync(sabotage);
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure, Describe(report));
        var finding = report.Findings.Single();
        finding.Check.ShouldBe(DatabaseHealthCheckKind.SchemaRoutines);
        finding.Details!["missing"].ShouldBe(trigger);
        report.FailureCategory.ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public async Task An_owner_invariant_trigger_that_is_not_deferred_is_reported()
    {
        // The last-owner check must run at COMMIT (DATABASE.md §13.2): an immediate constraint trigger is wrong.
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("DROP TRIGGER trg_users_owner_invariant ON pos.users");
            await owner.ExecAsync("""
                CREATE CONSTRAINT TRIGGER trg_users_owner_invariant
                AFTER INSERT OR UPDATE OF role_id, is_active OR DELETE ON pos.users
                NOT DEFERRABLE FOR EACH ROW EXECUTE FUNCTION pos.users_owner_invariant()
                """);
        }

        var report = await CheckAsync(db);

        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.SchemaRoutines, Describe(report));
    }

    [Theory]
    [InlineData("REVOKE INSERT ON pos.sales FROM yourpos_app", "sales:INSERT:missing")]
    [InlineData("GRANT UPDATE ON pos.sales TO yourpos_app", "sales:UPDATE:unexpected")]
    [InlineData("GRANT UPDATE (total) ON pos.sales TO yourpos_app", "sales:UPDATE:unexpected")]
    [InlineData("GRANT DELETE ON pos.audit_logs TO yourpos_app", "audit_logs:DELETE:unexpected")]
    [InlineData("REVOKE UPDATE (next_number) ON pos.document_counters FROM yourpos_app", "document_counters.next_number:UPDATE:missing")]
    [InlineData("GRANT INSERT ON pos.document_counters TO yourpos_app", "document_counters:INSERT:unexpected")]
    public async Task A_privilege_that_differs_from_the_matrix_means_grants_must_be_reapplied(string sabotage, string violation)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync(sabotage);
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure, Describe(report));
        var finding = report.Findings.Single();
        finding.Check.ShouldBe(DatabaseHealthCheckKind.Privileges);
        ((string)finding.Details!["violations"]).Split(',').ShouldContain(violation);
    }

    [Fact]
    public async Task Unreadable_migration_history_is_its_own_finding_not_a_connection_failure()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""REVOKE SELECT ON pos."__EFMigrationsHistory" FROM yourpos_app""");
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure, Describe(report));
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.MigrationHistoryAccess);
        report.PendingMigrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Redeploying_routines_and_grants_restores_health()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("DROP TRIGGER trg_expenses_void_once ON pos.expenses");
            await owner.ExecAsync("GRANT UPDATE ON pos.sales TO yourpos_app");
        }

        (await CheckAsync(db)).Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure);

        // grants.sql revokes everything before re-granting the matrix, so the stray UPDATE disappears too.
        await new YourPOS.Infrastructure.Persistence.Schema.DatabaseSchemaDeployer().DeployAsync(db.OwnerConnectionString, Ct);

        var report = await CheckAsync(db);
        report.Status.ShouldBe(DatabaseHealthStatus.Healthy, Describe(report));
        report.Findings.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_applied_migration_refuses_to_run()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""INSERT INTO pos."__EFMigrationsHistory" (migration_id, product_version) VALUES ('29991231235959_FromTheFuture', '99.0.0')""");
        }

        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.UnknownMigrationsApplied);
        report.UnknownAppliedMigrations.ShouldBe(["29991231235959_FromTheFuture"]);
        report.PendingMigrations.ShouldBeEmpty();
        report.FailureCategory.ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public async Task Running_as_the_owner_role_is_refused()
    {
        await using var db = await postgres.CreateDatabaseAsync();

        var report = await CheckAsync(db, PostgresFixture.OwnerRole);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
        report.Findings.ShouldContain(finding => finding.Check == DatabaseHealthCheckKind.ApplicationRole);
        report.FailureCategory.ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public async Task Running_as_a_superuser_is_refused()
    {
        await using var db = await postgres.CreateDatabaseAsync();

        var report = await CheckAsync(db, postgres.SuperuserName);

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
        report.Findings.ShouldContain(finding => finding.Check == DatabaseHealthCheckKind.ApplicationRole);
    }

    [Fact]
    public async Task A_wrong_password_is_a_credentials_failure()
    {
        await using var db = await postgres.CreateDatabaseAsync();

        var report = await CheckAsync(db, PostgresFixture.AppRole, "not-the-password");

        report.Status.ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Credentials);
    }

    [Fact]
    public async Task More_than_one_open_session_is_a_warning_only()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        await services.OpenSessionAsync(owner.Id);
        await using (var connection = await db.OpenOwnerAsync())
        {
            // Simulates a corrupted state the unique index normally prevents.
            await connection.ExecAsync("DROP INDEX pos.ux_cash_sessions_single_open");
        }

        await services.OpenSessionAsync(owner.Id);
        var report = await CheckAsync(db);

        report.Status.ShouldBe(DatabaseHealthStatus.Healthy);
        report.HasWarnings.ShouldBeTrue();
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.OpenCashSessions);
    }

    private static string Describe(DatabaseHealthReport report)
        => string.Join("; ", report.Findings.Select(finding =>
            $"{finding.Check} {finding.Severity} {string.Join(",", finding.Details?.Select(pair => $"{pair.Key}={pair.Value}") ?? [])}"));

    private static async Task<DatabaseHealthReport> CheckAsync(TestDatabase db, string username = PostgresFixture.AppRole, string? password = null)
    {
        var services = db.CreateServices(username: username, password: password);
        await using var scope = services.Scope();
        return await scope.Get<IDatabaseHealthCheck>().CheckAsync(Ct);
    }
}
