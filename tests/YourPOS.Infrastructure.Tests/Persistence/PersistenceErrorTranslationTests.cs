using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Domain.Catalog;
using YourPOS.Infrastructure.Errors;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class PersistenceErrorTranslationTests
{
    private readonly IExceptionTranslator[] _translators;

    public PersistenceErrorTranslationTests()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());
        _translators = [.. provider.GetServices<IExceptionTranslator>()];
    }

    [Fact]
    public void Optimistic_concurrency_failures_are_conflicts()
    {
        var error = Translate(new DbUpdateConcurrencyException("xmin changed"));

        error.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe(ErrorCodes.ConcurrencyConflict);
    }

    [Theory]
    [InlineData("ux_barcodes_code", CatalogErrors.DuplicateBarcode)]
    [InlineData("ux_products_sku_ci", "Catalog.DuplicateSku")]
    [InlineData("ux_users_username_ci", "Identity.DuplicateUsername")]
    [InlineData("ux_cash_sessions_single_open", "Cash.SessionAlreadyOpen")]
    [InlineData("ux_purchases_supplier_id_invoice_ref", "Purchasing.DuplicateSupplierInvoice")]
    public void Known_unique_constraints_map_to_their_codes_even_wrapped_by_ef(string constraint, string code)
    {
        var error = Translate(new DbUpdateException("save failed", Postgres(PostgresErrorCodes.UniqueViolation, constraint)));

        error.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe(code);
    }

    [Fact]
    public void Document_number_and_ledger_uniqueness_stay_generic_conflicts()
        => Translate(Postgres(PostgresErrorCodes.UniqueViolation, "ux_sales_sale_number")).Code.ShouldBe(ErrorCodes.ConcurrencyConflict);

    [Theory]
    [InlineData("YP001", "Cash.SessionClosed")]
    [InlineData("YP002", "Cash.SessionInvalidChange")]
    [InlineData("YP003", "Expenses.AlreadyVoided")]
    [InlineData("YP004", "Expenses.InvalidChange")]
    [InlineData("YP005", "Identity.LastActiveOwner")]
    public void Routine_trigger_errors_are_business_rules(string sqlState, string code)
    {
        var error = Translate(new DbUpdateException("save failed", Postgres(sqlState)));

        error.Category.ShouldBe(ErrorCategory.BusinessRule);
        error.Code.ShouldBe(code);
        error.MessageKey.ShouldBe("Error." + code);
    }

    [Fact]
    public void A_lock_timeout_is_a_conflict_not_an_outage()
    {
        // 55P03 is transient for Npgsql; without the explicit mapping it would surface as DatabaseUnavailable (review B8).
        var error = Translate(new DbUpdateException("save failed", Postgres(PostgresErrorCodes.LockNotAvailable)));

        error.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe(PersistenceConflictCodes.LockTimeout);
        error.Code.ShouldBe("Persistence.LockTimeout");
        error.MessageKey.ShouldBe("Error.Persistence.LockTimeout");
    }

    [Fact]
    public void A_missing_privilege_is_a_configuration_failure_with_its_own_log_event()
    {
        var logger = new EventCapturingLogger();
        var translator = new NpgsqlExceptionTranslator(UniqueConstraintErrorMap.CreateDefault(), logger);

        translator.TryTranslate(new DbUpdateException("save failed", Postgres(PostgresErrorCodes.InsufficientPrivilege)), out var error)
            .ShouldBeTrue();

        error!.Category.ShouldBe(ErrorCategory.ConfigurationFailure);
        error.Code.ShouldBe(ErrorCodes.ConfigurationInvalid);
        var entry = logger.Entries.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(NpgsqlExceptionTranslator.PermissionDeniedEventId);
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Message.ShouldContain("42501");

        // Through the DI-registered translators too (no logger dependency required to translate).
        Translate(Postgres(PostgresErrorCodes.InsufficientPrivilege)).Category.ShouldBe(ErrorCategory.ConfigurationFailure);
    }

    [Fact]
    public void An_idle_in_transaction_timeout_is_database_unavailable()
    {
        // 25P03: the server ended the session and rolled its transaction back; the user retries once it is back.
        var error = Translate(new DbUpdateException("save failed", Postgres("25P03")));

        error.Category.ShouldBe(ErrorCategory.DatabaseUnavailable);
        error.Code.ShouldBe(ErrorCodes.DatabaseUnavailable);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    public void Serialization_failures_and_deadlocks_stay_generic_conflicts(string sqlState)
    {
        var error = Translate(Postgres(sqlState));

        error.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe(ErrorCodes.ConcurrencyConflict);
    }

    private Error Translate(Exception exception)
    {
        foreach (var translator in _translators)
        {
            if (translator.TryTranslate(exception, out var error))
            {
                return error!;
            }
        }

        throw new ShouldAssertException($"No translator handled {exception.GetType().Name}.");
    }

    private static PostgresException Postgres(string sqlState, string? constraint = null)
        => new("message", "ERROR", "ERROR", sqlState, constraintName: constraint);

    private sealed class EventCapturingLogger : ILogger<NpgsqlExceptionTranslator>
    {
        public List<(LogLevel Level, EventId EventId, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, eventId, formatter(state, exception)));
    }
}
