using YourPOS.Application.Common;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The startup database checks of DATABASE.md §14, run before login and on demand from Settings. Cheap catalog queries
/// only; never mutates data and never applies migrations (the app never auto-migrates, D16). Never throws because the
/// database is unreachable or misconfigured: that is reported as a categorized <see cref="DatabaseHealthReport"/>.
/// </summary>
public interface IDatabaseHealthCheck
{
    Task<DatabaseHealthReport> CheckAsync(CancellationToken ct);
}

/// <summary>Overall outcome, in decreasing severity order of evaluation.</summary>
public enum DatabaseHealthStatus
{
    /// <summary>Every startup check passed (warnings may still be present).</summary>
    Healthy,

    /// <summary>The database lacks migrations the app ships: block business use, offer the maintenance upgrade (§12).</summary>
    MigrationsPending,

    /// <summary>The database has migrations this app does not know (DB newer than app): refuse to run (§12 version skew).</summary>
    UnknownMigrationsApplied,

    /// <summary>Reachable, but the server, role, session or extension is not as required: refuse to run.</summary>
    ConfigurationFailure,

    /// <summary>No connection within the time limit (is the PostgreSQL service running?).</summary>
    Unavailable,
}

/// <summary>The individual DATABASE.md §14 checks.</summary>
public enum DatabaseHealthCheckKind
{
    Connection,
    Credentials,
    ServerVersion,
    Encoding,

    /// <summary>
    /// The database does not use the builtin locale provider with <c>C.UTF-8</c> (owner ruling D16) — ordering and case
    /// mapping would depend on the operating system — or its libc LC_CTYPE is C/POSIX, which makes trigram search blind to
    /// Arabic letters. It cannot be changed in place — restore a backup into a database created with the required locale.
    /// </summary>
    Collation,

    ApplicationRole,
    SessionTimeZone,
    Migrations,
    TrigramExtension,
    OpenCashSessions,

    /// <summary>
    /// The routines.sql triggers (cash-session guard, expense void-once, deferred owner invariant) are missing: the schema
    /// deployment is incomplete — re-run the deployer (migrate → routines → grants, DATABASE.md §13).
    /// </summary>
    SchemaRoutines,

    /// <summary>
    /// The app role lacks a privilege of the DATABASE.md §5 matrix or holds one it must not (for example UPDATE on
    /// <c>sales</c>): grants.sql did not run or was altered — re-run the deployer.
    /// </summary>
    Privileges,

    /// <summary>The app role cannot read the migration history table, so the schema version cannot be verified.</summary>
    MigrationHistoryAccess,
}

public enum DatabaseHealthSeverity
{
    /// <summary>Logged and shown, but the app may run (for example more than one open cash session).</summary>
    Warning,

    /// <summary>Determines a non-healthy <see cref="DatabaseHealthStatus"/>.</summary>
    Failure,
}

/// <summary>One failed or suspicious check. <paramref name="Details"/> holds language-neutral values only, never secrets.</summary>
public sealed record DatabaseHealthFinding(
    DatabaseHealthCheckKind Check,
    DatabaseHealthSeverity Severity,
    IReadOnlyDictionary<string, object>? Details = null);

/// <summary>The result of <see cref="IDatabaseHealthCheck.CheckAsync"/>.</summary>
public sealed record DatabaseHealthReport(
    DatabaseHealthStatus Status,
    IReadOnlyList<DatabaseHealthFinding> Findings,
    IReadOnlyList<string> PendingMigrations,
    IReadOnlyList<string> UnknownAppliedMigrations)
{
    public bool HasWarnings => Findings.Any(finding => finding.Severity == DatabaseHealthSeverity.Warning);

    /// <summary>
    /// The ARCHITECTURE §13 category the UI presents for a refusing status; null when the app may proceed
    /// (<see cref="DatabaseHealthStatus.Healthy"/>) or must show the maintenance/upgrade screen
    /// (<see cref="DatabaseHealthStatus.MigrationsPending"/>).
    /// </summary>
    public ErrorCategory? FailureCategory => Status switch
    {
        DatabaseHealthStatus.Unavailable => ErrorCategory.DatabaseUnavailable,
        DatabaseHealthStatus.ConfigurationFailure or DatabaseHealthStatus.UnknownMigrationsApplied => ErrorCategory.ConfigurationFailure,
        _ => null,
    };
}
