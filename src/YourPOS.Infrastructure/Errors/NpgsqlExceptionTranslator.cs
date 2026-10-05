using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;

namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// Database rows of the ARCHITECTURE §13.2 table: Npgsql/PostgreSQL exceptions (searched along the inner-exception
/// chain, so EF Core's DbUpdateException translates the same way), EF Core's optimistic-concurrency failure
/// (<c>xmin</c>, DATABASE.md §2.7) → Conflict, and the routines.sql trigger errors (SQLSTATE class YP) → BusinessRule.
/// Never copies exception text into the error: SQL and values stay in the log only.
/// </summary>
/// <param name="constraintMap">Unique-constraint name → error code.</param>
/// <param name="logger">
/// Receives the dedicated permission-denied event (<see cref="PermissionDeniedEventId"/>); optional so that tests and
/// tools can translate without a logging pipeline.
/// </param>
public sealed partial class NpgsqlExceptionTranslator(UniqueConstraintErrorMap constraintMap, ILogger<NpgsqlExceptionTranslator>? logger = null)
    : IExceptionTranslator
{
    /// <summary>
    /// Log event of SQLSTATE 42501 (<c>insufficient_privilege</c>). Distinct from the pipeline's generic translated-failure
    /// event (1003) so that support can find an incomplete schema deployment (grants.sql not run, DATABASE.md §13.1) or a
    /// wrong connection role without reading every conflict.
    /// </summary>
    public const int PermissionDeniedEventId = 2301;

    /// <summary>SQLSTATE 25P03 <c>idle_in_transaction_session_timeout</c> (no Npgsql constant).</summary>
    internal const string IdleInTransactionSessionTimeout = "25P03";

    private readonly UniqueConstraintErrorMap _constraintMap = constraintMap ?? throw new ArgumentNullException(nameof(constraintMap));
    private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;

    public bool TryTranslate(Exception exception, out Error? error)
    {
        ArgumentNullException.ThrowIfNull(exception);
        error = null;

        if (Find<DbUpdateConcurrencyException>(exception) is not null)
        {
            error = Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict);
            return true;
        }

        var npgsql = Find<NpgsqlException>(exception);
        if (npgsql is null)
        {
            return false;
        }

        if (npgsql is PostgresException postgres)
        {
            error = TranslatePostgres(postgres);
            return error is not null;
        }

        if (npgsql.IsTransient || Find<SocketException>(npgsql) is not null || Find<TimeoutException>(npgsql) is not null)
        {
            error = Error.Create(ErrorCategory.DatabaseUnavailable, ErrorCodes.DatabaseUnavailable);
            return true;
        }

        return false;
    }

    private Error? TranslatePostgres(PostgresException postgres)
    {
        switch (postgres.SqlState)
        {
            case PostgresErrorCodes.UniqueViolation:
                return _constraintMap.TryGetCode(postgres.ConstraintName, out var code)
                    ? Error.Create(ErrorCategory.Conflict, code)
                    : Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict);

            // routines.sql triggers (stable contract, header of routines.sql). The handlers check these rules first;
            // reaching the trigger means a race or a bug, reported as the business rule it protects.
            case "YP001":
                return Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.CashSessionClosed);
            case "YP002":
                return Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.CashSessionInvalidChange);
            case "YP003":
                return Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.ExpenseAlreadyVoided);
            case "YP004":
                return Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.ExpenseInvalidChange);
            case "YP005":
                return Error.Create(ErrorCategory.BusinessRule, PersistenceConflictCodes.OwnerInvariant);

            case PostgresErrorCodes.SerializationFailure:
            case PostgresErrorCodes.DeadlockDetected:
                return Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict);

            // The session lock_timeout expired (or a NOWAIT lock was refused) while another command held the row: a
            // short-lived conflict, not an outage. Checked before the transient default, which would otherwise report it
            // as DatabaseUnavailable.
            case PostgresErrorCodes.LockNotAvailable:
                return Error.Create(ErrorCategory.Conflict, PersistenceConflictCodes.LockTimeout);

            // idle_in_transaction_session_timeout ended the session (and rolled back its transaction): nothing was written
            // and the connection is gone, so the user sees "database unavailable, try again", not a conflict.
            case IdleInTransactionSessionTimeout:
                return Error.Create(ErrorCategory.DatabaseUnavailable, ErrorCodes.DatabaseUnavailable);

            // The app role lacks a privilege the code relies on: grants.sql/routines.sql did not run after a migration,
            // or the app connected as the wrong role. An installation problem the user cannot fix by retrying.
            case PostgresErrorCodes.InsufficientPrivilege:
                LogPermissionDenied(_logger, postgres.MessageText);
                return Error.Create(ErrorCategory.ConfigurationFailure, ErrorCodes.ConfigurationInvalid);

            // Wrong role password, role or database missing: an installation/configuration problem, not an outage.
            case PostgresErrorCodes.InvalidPassword:
            case PostgresErrorCodes.InvalidAuthorizationSpecification:
            case PostgresErrorCodes.InvalidCatalogName:
                return Error.Create(ErrorCategory.ConfigurationFailure, ErrorCodes.ConfigurationInvalid);

            default:
                // Class 08 (connection exception), shutdown/startup states, too many connections, and anything Npgsql
                // itself classifies as transient.
                return postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
                       || postgres.SqlState is PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown
                           or PostgresErrorCodes.CannotConnectNow or PostgresErrorCodes.TooManyConnections
                       || postgres.IsTransient
                    ? Error.Create(ErrorCategory.DatabaseUnavailable, ErrorCodes.DatabaseUnavailable)
                    : null;
        }
    }

    // MessageText names the object ("permission denied for table sales"); it never contains row values.
    [LoggerMessage(EventId = PermissionDeniedEventId, Level = LogLevel.Error,
        Message = "Database permission denied (SQLSTATE 42501): {Detail}. The schema deployment (grants.sql) is incomplete or the connection uses the wrong role")]
    private static partial void LogPermissionDenied(ILogger logger, string detail);

    private static T? Find<T>(Exception exception)
        where T : Exception
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is T match)
            {
                return match;
            }
        }

        return null;
    }
}
