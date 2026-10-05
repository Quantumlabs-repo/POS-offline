using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence.Health;
using YourPOS.Infrastructure.Persistence.Schema;

namespace YourPOS.Infrastructure.Tests.Persistence;

/// <summary>
/// Review A2/C3/A7: the health check refuses a database whose routines.sql / grants.sql step is incomplete, and reports
/// unreadable migration history separately from connection problems. Pure evaluation; the SQL is covered by the
/// integration tests (HealthCheckTests).
/// </summary>
public sealed class DatabaseHealthDeploymentTests
{
    private static readonly DatabaseHealthCheck.DeploymentFacts Complete = new(true, [], [], true);

    [Fact]
    public void A_complete_deployment_adds_no_finding()
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(Complete, findings);

        findings.ShouldBeEmpty();
        Complete.CanCompareMigrations.ShouldBeTrue();
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.Healthy);
    }

    [Fact]
    public void Missing_triggers_are_a_schema_routines_failure()
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(Complete with { MissingTriggers = ["trg_expenses_void_once", "trg_users_owner_invariant"] }, findings);

        var finding = findings.Single();
        finding.Check.ShouldBe(DatabaseHealthCheckKind.SchemaRoutines);
        finding.Severity.ShouldBe(DatabaseHealthSeverity.Failure);
        finding.Details!["missing"].ShouldBe("trg_expenses_void_once,trg_users_owner_invariant");
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
    }

    [Fact]
    public void Privilege_violations_are_a_privileges_failure()
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(Complete with { PrivilegeViolations = ["sales:UPDATE:unexpected"] }, findings);

        findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Privileges);
        findings.Single().Details!["violations"].ShouldBe("sales:UPDATE:unexpected");
        new DatabaseHealthReport(DatabaseHealthCheck.StatusOf(findings, [], []), findings, [], []).FailureCategory
            .ShouldBe(Application.Common.ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public void Without_usage_on_pos_only_the_schema_privilege_is_reported_and_migrations_are_not_compared()
    {
        var facts = new DatabaseHealthCheck.DeploymentFacts(false, [], ["sales:INSERT:missing"], false);
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(facts, findings);

        findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Privileges);
        findings.Single().Details!["missing"].ShouldBe("pos:USAGE");
        facts.CanCompareMigrations.ShouldBeFalse();
    }

    [Fact]
    public void Unreadable_migration_history_is_its_own_check()
    {
        var facts = Complete with { CanReadMigrationHistory = false };
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(facts, findings);

        findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.MigrationHistoryAccess);
        facts.CanCompareMigrations.ShouldBeFalse();
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
    }

    [Fact]
    public void A_missing_history_table_still_compares_migrations()
        => (Complete with { CanReadMigrationHistory = null }).CanCompareMigrations.ShouldBeTrue();

    [Fact]
    public void Catalog_query_reads_system_catalogs_only()
    {
        // It must work before grants.sql gave USAGE on pos (the never-deployed case reports Privileges, not Connection).
        DatabaseHealthCheck.CatalogSql.ShouldNotContain("pos.");
        DatabaseHealthCheck.DeploymentSql.ShouldNotContain("pos.");
    }

    [Fact]
    public void Superuser_provisioning_is_not_public_api()
    {
        // Review C4: dev/test-only superuser code stays out of the shipped public surface (tests use InternalsVisibleTo).
        typeof(DatabaseProvisioner).IsPublic.ShouldBeFalse();
        typeof(DatabaseSchemaDeployer).Assembly.GetExportedTypes().ShouldNotContain(typeof(DatabaseProvisioner));
    }
}
