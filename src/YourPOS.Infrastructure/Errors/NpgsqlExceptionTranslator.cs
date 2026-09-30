using System.Net.Sockets;
using Npgsql;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Common;

namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// Npgsql/PostgreSQL rows of the ARCHITECTURE §13.2 table. Searches the inner-exception chain so wrapped exceptions
/// (for example EF Core's DbUpdateException in Phase 2) translate the same way. Never copies exception text into the
/// error: SQL and values stay in the log only.
/// </summary>
public sealed class NpgsqlExceptionTranslator(UniqueConstraintErrorMap constraintMap) : IExceptionTranslator
{
    private readonly UniqueConstraintErrorMap _constraintMap = constraintMap ?? throw new ArgumentNullException(nameof(constraintMap));

    public bool TryTranslate(Exception exception, out Error? error)
    {
        ArgumentNullException.ThrowIfNull(exception);
        error = null;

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

            case PostgresErrorCodes.SerializationFailure:
            case PostgresErrorCodes.DeadlockDetected:
                return Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict);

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
