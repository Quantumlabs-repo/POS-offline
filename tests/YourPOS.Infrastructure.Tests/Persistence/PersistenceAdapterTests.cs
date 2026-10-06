using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Domain.Documents;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Health;
using YourPOS.Infrastructure.Persistence.Repositories;
using YourPOS.Infrastructure.Persistence.Schema;

namespace YourPOS.Infrastructure.Tests.Persistence;

/// <summary>Adapter behavior that needs no database: guards, validation, pure evaluation and offline failure handling.</summary>
public sealed class PersistenceAdapterTests : IDisposable
{
    private readonly PosDbContext _context = OfflineContext.Create();

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task Locks_and_number_allocation_refuse_to_run_outside_the_command_transaction()
    {
        // These checks fire before any connection attempt (the offline context would otherwise fail differently).
        (await Should.ThrowAsync<InvalidOperationException>(() => new DocumentNumberAllocator(_context).NextAsync(DocumentKind.Sale, default)))
            .Message.ShouldContain("transaction");
        await Should.ThrowAsync<InvalidOperationException>(() => new InventoryRepository(_context).GetForUpdateAsync([Guid.CreateVersion7()], default));
        await Should.ThrowAsync<InvalidOperationException>(() => new CashSessionRepository(_context).GetOpenForUpdateAsync(default));
        await Should.ThrowAsync<InvalidOperationException>(() => new SaleRepository(_context).LockForReturnAsync(Guid.CreateVersion7(), default));
    }

    [Fact]
    public async Task Draft_upsert_validates_terminal_payload_and_version_before_touching_the_database()
    {
        var store = new CheckoutDraftStore(_context, new StagedCheckoutDraftDeletion());
        using var array = JsonDocument.Parse("[1,2]");
        using var empty = JsonDocument.Parse("{}");

        await Should.ThrowAsync<ArgumentException>(() => store.UpsertAsync(Draft(array.RootElement, 1), default));
        await Should.ThrowAsync<ArgumentException>(() => store.UpsertAsync(Draft(empty.RootElement, 0), default));
        await Should.ThrowAsync<ArgumentException>(() => store.UpsertAsync(Draft(empty.RootElement, 1) with { TerminalId = "till-2" }, default));
    }

    [Fact]
    public void Draft_delete_is_staged_for_the_unit_of_work()
    {
        var staged = new StagedCheckoutDraftDeletion();
        var store = new CheckoutDraftStore(_context, staged);

        staged.IsStaged.ShouldBeFalse();
        store.Delete();
        staged.IsStaged.ShouldBeTrue();
    }

    [Fact]
    public async Task Health_check_reports_an_unreachable_server_as_unavailable_without_throwing()
    {
        await using var dataSource = NpgsqlDataSource.Create(OfflineContext.ConnectionString);
        var check = new DatabaseHealthCheck(dataSource, _context, NullLogger<DatabaseHealthCheck>.Instance);

        var report = await check.CheckAsync(TestContext.Current.CancellationToken);

        report.Status.ShouldBe(DatabaseHealthStatus.Unavailable);
        report.FailureCategory.ShouldBe(ErrorCategory.DatabaseUnavailable);
        report.Findings.Single().Check.ShouldBe(DatabaseHealthCheckKind.Connection);
    }

    [Fact]
    public void Health_evaluation_flags_each_configuration_problem()
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(new DatabaseHealthCheck.CatalogFacts(160004, "SQL_ASCII", "c", null, "en_US.UTF-8", "postgres", true, "Asia/Beirut", false, 2), findings);

        findings.Where(finding => finding.Severity == DatabaseHealthSeverity.Failure).Select(finding => finding.Check).ShouldBe(
        [
            DatabaseHealthCheckKind.ServerVersion,
            DatabaseHealthCheckKind.Encoding,
            DatabaseHealthCheckKind.Collation,
            DatabaseHealthCheckKind.ApplicationRole,
            DatabaseHealthCheckKind.SessionTimeZone,
            DatabaseHealthCheckKind.TrigramExtension,
        ]);
        findings.Single(finding => finding.Severity == DatabaseHealthSeverity.Warning).Check.ShouldBe(DatabaseHealthCheckKind.OpenCashSessions);
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
    }

    [Theory]
    [InlineData("c", null, "en_US.UTF-8")]  // libc (the OS locale decides ordering)
    [InlineData("i", "und", "en_US.UTF-8")]  // ICU
    [InlineData("b", "C", "C.UTF-8")]        // builtin, but byte semantics only (no Unicode case mapping)
    [InlineData("b", "c.utf-8", "C.UTF-8")]  // the catalog value is exact
    [InlineData("b", "C.UTF-8", "C")]        // pg_trgm would see no Arabic letters
    [InlineData("b", "C.UTF-8", "POSIX")]
    public void Health_evaluation_refuses_any_locale_but_builtin_C_UTF8_with_a_utf8_ctype(string provider, string? locale, string ctype)
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(new DatabaseHealthCheck.CatalogFacts(170006, "UTF8", provider, locale, ctype, "yourpos_app", false, "UTC", true, 0), findings);

        var finding = findings.Single();
        finding.Check.ShouldBe(DatabaseHealthCheckKind.Collation);
        finding.Severity.ShouldBe(DatabaseHealthSeverity.Failure);
        finding.Details!["localeProvider"].ShouldBe(provider);
        finding.Details["locale"].ShouldBe(locale ?? string.Empty);
        finding.Details["ctype"].ShouldBe(ctype);
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.ConfigurationFailure);
    }

    [Fact]
    public void Health_evaluation_accepts_a_correct_server_and_orders_migration_states()
    {
        var findings = new List<DatabaseHealthFinding>();
        DatabaseHealthCheck.Evaluate(new DatabaseHealthCheck.CatalogFacts(170006, "UTF8", "b", "C.UTF-8", "C.UTF-8", "yourpos_app", false, "UTC", true, 1), findings);

        findings.ShouldBeEmpty();
        DatabaseHealthCheck.StatusOf(findings, [], []).ShouldBe(DatabaseHealthStatus.Healthy);
        DatabaseHealthCheck.StatusOf(findings, ["20261001_Initial"], []).ShouldBe(DatabaseHealthStatus.MigrationsPending);
        DatabaseHealthCheck.StatusOf(findings, ["a"], ["b"]).ShouldBe(DatabaseHealthStatus.UnknownMigrationsApplied);
        new DatabaseHealthReport(DatabaseHealthStatus.MigrationsPending, findings, ["a"], []).FailureCategory.ShouldBeNull();
        new DatabaseHealthReport(DatabaseHealthStatus.UnknownMigrationsApplied, findings, [], ["b"]).FailureCategory
            .ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public void Document_number_reconciliation_detects_gaps_lag_and_double_explanations()
    {
        new DocumentNumberReconciliation(DocumentKind.Sale, 11, 7, 10, 3, 9, 0, 0).IsConsistent.ShouldBeTrue();
        new DocumentNumberReconciliation(DocumentKind.Sale, 1, 0, 0, 0, 0, 0, 0).IsConsistent.ShouldBeTrue();
        new DocumentNumberReconciliation(DocumentKind.Sale, 11, 9, 10, 0, 0, 0, 0).IsConsistent.ShouldBeFalse();
        new DocumentNumberReconciliation(DocumentKind.Sale, 5, 4, 7, 0, 0, 0, 0).IsConsistent.ShouldBeFalse();
        new DocumentNumberReconciliation(DocumentKind.Sale, 11, 7, 10, 3, 9, 1, 0).IsConsistent.ShouldBeFalse();
        new DocumentNumberReconciliation(DocumentKind.Sale, 11, 7, 10, 3, 9, 0, 1).IsConsistent.ShouldBeFalse();
    }

    [Fact]
    public void Design_time_factory_reads_the_connection_argument_and_otherwise_holds_no_secret()
    {
        var factory = new DesignTimePosDbContextFactory();

        using (var fromArgs = factory.CreateDbContext(["--connection", "Host=example;Database=d;Username=yourpos_owner"]))
        {
            new NpgsqlConnectionStringBuilder(fromArgs.Database.GetConnectionString()).Host.ShouldBe("example");
        }

        if (Environment.GetEnvironmentVariable(DesignTimePosDbContextFactory.ConnectionVariable) is null)
        {
            using var placeholder = factory.CreateDbContext([]);
            new NpgsqlConnectionStringBuilder(placeholder.Database.GetConnectionString()).Password.ShouldBeNull();
        }
    }

    [Fact]
    public void Shipped_sql_artifacts_are_embedded()
    {
        SqlArtifacts.Routines.ShouldContain("routines.sql must be executed as yourpos_owner");
        SqlArtifacts.Grants.ShouldContain("grants.sql must be executed as yourpos_owner");
    }

    [Theory]
    [InlineData("YourPOS")]
    [InlineData("pos; DROP DATABASE postgres")]
    [InlineData("")]
    [InlineData("1db")]
    public async Task Provisioner_rejects_non_identifier_database_names(string name)
        => await Should.ThrowAsync<ArgumentException>(() => DatabaseProvisioner.ProvisionAsync(
            OfflineContext.ConnectionString, name, new DatabaseRolePasswords("o", "a", "b"), "SELECT 1", "SELECT 1", default));

    [Fact]
    public void Role_passwords_never_appear_in_their_string_form()
        => new DatabaseRolePasswords("owner-secret", "app-secret", "backup-secret").ToString().ShouldNotContain("secret");

    private static CheckoutDraft Draft(JsonElement payload, int version)
        => new(CheckoutDraft.MainTerminal, Guid.CreateVersion7(), Guid.CreateVersion7(), null, payload, version, DateTimeOffset.UnixEpoch);
}
