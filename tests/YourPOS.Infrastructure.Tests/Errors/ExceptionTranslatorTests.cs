using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;
using YourPOS.Infrastructure.Backup;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Errors;
using YourPOS.Infrastructure.Hardware;
using YourPOS.Infrastructure.Persistence.Credentials;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Errors;

public sealed class ExceptionTranslatorTests
{
    private readonly IExceptionTranslator[] _translators;

    public ExceptionTranslatorTests()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());
        _translators = [.. provider.GetServices<IExceptionTranslator>()];
    }

    public static TheoryData<Exception> DatabaseUnavailable => new()
    {
        new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused)),
        new NpgsqlException("Timeout", new TimeoutException()),
        new NpgsqlException("I/O", new IOException("reset")),
        new InvalidOperationException("wrapped", new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused))),
        Postgres("57P01"),
        Postgres("08006"),
        Postgres("53300"),
    };

    [Fact]
    public void All_translators_are_registered()
        => _translators.Select(t => t.GetType()).ShouldBe(
            [typeof(NpgsqlExceptionTranslator), typeof(ConfigurationExceptionTranslator), typeof(DeviceExceptionTranslator)],
            ignoreOrder: true);

    [Theory]
    [MemberData(nameof(DatabaseUnavailable))]
    public void Connection_failures_are_DatabaseUnavailable(Exception exception)
    {
        var error = Translate(exception);

        error.Category.ShouldBe(ErrorCategory.DatabaseUnavailable);
        error.Code.ShouldBe(ErrorCodes.DatabaseUnavailable);
        error.MessageKey.ShouldBe("Error." + ErrorCodes.DatabaseUnavailable);
    }

    [Fact]
    public void Unique_violation_on_an_unknown_constraint_is_a_generic_conflict()
    {
        var error = Translate(Postgres(PostgresErrorCodes.UniqueViolation, constraint: "ux_unknown"));

        error.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe(ErrorCodes.ConcurrencyConflict);
    }

    [Fact]
    public void Unique_violation_on_a_known_constraint_uses_its_code()
    {
        var translator = new NpgsqlExceptionTranslator(new UniqueConstraintErrorMap([new("ux_barcodes_code", "Barcode.Duplicate")]));

        translator.TryTranslate(Postgres(PostgresErrorCodes.UniqueViolation, constraint: "ux_barcodes_code"), out var error).ShouldBeTrue();

        error!.Category.ShouldBe(ErrorCategory.Conflict);
        error.Code.ShouldBe("Barcode.Duplicate");
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure, ErrorCategory.Conflict)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, ErrorCategory.Conflict)]
    [InlineData(PostgresErrorCodes.InvalidPassword, ErrorCategory.ConfigurationFailure)]
    [InlineData(PostgresErrorCodes.InvalidCatalogName, ErrorCategory.ConfigurationFailure)]
    public void Other_known_states_are_categorized(string sqlState, ErrorCategory expected)
        => Translate(Postgres(sqlState)).Category.ShouldBe(expected);

    [Fact]
    public void Unrecognized_postgres_errors_are_left_for_Unexpected()
        => _translators.Any(t => t.TryTranslate(Postgres(PostgresErrorCodes.SyntaxError), out _)).ShouldBeFalse();

    [Fact]
    public void Options_validation_is_ConfigurationFailure_with_key_names_only()
    {
        var exception = new OptionsValidationException(
            Options.DefaultName, typeof(HardwareOptions),
            [OptionsFailure.For("Hardware:ReceiptPrinter:PaperWidthMm", "must be 80 or 58.")]);

        var error = Translate(exception);

        error.Category.ShouldBe(ErrorCategory.ConfigurationFailure);
        error.Code.ShouldBe(ErrorCodes.ConfigurationInvalid);
        error.Args!["Section"].ShouldBe("Hardware");
        error.Args["Keys"].ShouldBe("Hardware:ReceiptPrinter:PaperWidthMm");
    }

    [Fact]
    public void Missing_credential_is_ConfigurationFailure()
    {
        var error = Translate(new DatabaseCredentialUnavailableException("db-app.cred", "missing"));

        error.Category.ShouldBe(ErrorCategory.ConfigurationFailure);
        error.Args!["Keys"].ShouldBe("db-app.cred");
    }

    [Fact]
    public void Device_and_backup_exceptions_map_to_their_categories()
    {
        Translate(new PrinterException("offline")).ShouldSatisfyAllConditions(
            e => e.Category.ShouldBe(ErrorCategory.PrinterUnavailable),
            e => e.Code.ShouldBe(ErrorCodes.PrinterUnavailable));
        Translate(new CashDrawerException("no pulse")).ShouldSatisfyAllConditions(
            e => e.Category.ShouldBe(ErrorCategory.CashDrawerUnavailable),
            e => e.Code.ShouldBe(ErrorCodes.CashDrawerUnavailable));
        Translate(new BackupProcessException("pg_dump failed") { ExitCode = 1 }).ShouldSatisfyAllConditions(
            e => e.Category.ShouldBe(ErrorCategory.BackupFailure),
            e => e.Code.ShouldBe(ErrorCodes.BackupFailed));
    }

    [Fact]
    public void Unrelated_exceptions_are_not_translated()
        => _translators.Any(t => t.TryTranslate(new InvalidOperationException("bug"), out _)).ShouldBeFalse();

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
}
