using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.Infrastructure.Persistence.Health;

/// <summary>
/// The DATABASE.md §14 startup checks: connect within 5 s, PostgreSQL ≥ 17 with UTF8 and the builtin <c>C.UTF-8</c>
/// locale and a UTF-8 LC_CTYPE (owner ruling D16), running as the non-superuser
/// <c>yourpos_app</c>, session TimeZone UTC, applied migrations equal to the shipped ones, <c>pg_trgm</c> in <c>ext</c>,
/// the post-migration deployment steps (routines.sql triggers and grants.sql privileges, review A2/C3) and at most one
/// OPEN cash session (warning). A handful of catalog queries; never writes, never migrates.
/// </summary>
public sealed partial class DatabaseHealthCheck(
    NpgsqlDataSource dataSource,
    PosDbContext context,
    ILogger<DatabaseHealthCheck> logger) : IDatabaseHealthCheck
{
    public const int MinimumServerVersion = 170000;
    public const string ApplicationRole = "yourpos_app";

    /// <summary><c>pg_database.datlocprovider</c> of the builtin provider (D16).</summary>
    public const string RequiredLocaleProvider = "b";

    /// <summary><c>pg_database.datlocale</c> required with the builtin provider (D16).</summary>
    public const string RequiredLocale = "C.UTF-8";
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Server, session and role facts. Reads system catalogs only, so it works before grants.sql ran.</summary>
    internal const string CatalogSql = """
        SELECT current_setting('server_version_num')::int,
               pg_encoding_to_char(d.encoding),
               d.datlocprovider::text,
               d.datlocale,
               d.datctype,
               current_user::text,
               r.rolsuper,
               current_setting('TimeZone'),
               EXISTS (SELECT 1 FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
                       WHERE e.extname = 'pg_trgm' AND n.nspname = 'ext')
        FROM pg_database d
        JOIN pg_roles r ON r.rolname = current_user
        WHERE d.datname = current_database()
        """;

    /// <summary>
    /// Whether routines.sql and grants.sql ran after the migrations (DATABASE.md §13, Phase 2 decision 7): the three
    /// canonical triggers exist with the right deferral, and the current role holds a representative sample of the §5
    /// privilege matrix — one probe per matrix class, both granted and withheld (the full matrix is CI's grant-matrix
    /// test). Privileges are probed by OID, which needs no USAGE on schema <c>pos</c>; objects of a table or column that
    /// does not exist yet are skipped (that is the migration check's finding, not a deployment one).
    /// </summary>
    internal const string DeploymentSql = """
        WITH pos_schema AS (SELECT oid FROM pg_namespace WHERE nspname = 'pos'),
             tables AS (SELECT c.oid, c.relname::text AS name FROM pg_class c JOIN pos_schema ns ON c.relnamespace = ns.oid),
             expected_triggers (table_name, trigger_name, deferred) AS (VALUES
                ('cash_sessions', 'trg_cash_sessions_guard', false),
                ('expenses', 'trg_expenses_void_once', false),
                ('users', 'trg_users_owner_invariant', true)),
             expected_privileges (table_name, column_name, privilege, granted) AS (VALUES
                ('sales', NULL, 'INSERT', true),
                ('sales', NULL, 'UPDATE', false),
                ('sales', NULL, 'DELETE', false),
                ('stock_movements', NULL, 'UPDATE', false),
                ('audit_logs', NULL, 'INSERT', true),
                ('audit_logs', NULL, 'UPDATE', false),
                ('audit_logs', NULL, 'DELETE', false),
                ('document_counters', NULL, 'INSERT', false),
                ('document_counters', 'next_number', 'UPDATE', true),
                ('document_counters', 'document_type', 'UPDATE', false),
                ('expenses', 'voided_at', 'UPDATE', true),
                ('expenses', 'amount', 'UPDATE', false),
                ('products', NULL, 'UPDATE', true),
                ('products', NULL, 'DELETE', false),
                ('checkout_drafts', NULL, 'DELETE', true),
                ('cash_sessions', NULL, 'TRUNCATE', false)),
             privilege_probes AS (
                SELECT e.table_name, e.column_name, e.privilege, e.granted,
                       -- By attnum: a column a pending migration will add does not exist yet; the name form would raise
                       -- 42703, the attnum form (strict) yields NULL and the probe is skipped like a missing table.
                       CASE WHEN e.column_name IS NOT NULL THEN has_column_privilege(t.oid,
                                (SELECT a.attnum FROM pg_attribute a
                                 WHERE a.attrelid = t.oid AND a.attname = e.column_name AND a.attnum > 0 AND NOT a.attisdropped),
                                e.privilege)
                            WHEN NOT e.granted AND e.privilege IN ('SELECT', 'INSERT', 'UPDATE')
                                THEN has_any_column_privilege(t.oid, e.privilege)
                            ELSE has_table_privilege(t.oid, e.privilege) END AS actual
                FROM expected_privileges e JOIN tables t ON t.name = e.table_name)
        SELECT
            COALESCE((SELECT has_schema_privilege(ns.oid, 'USAGE') FROM pos_schema ns), false),
            ARRAY(SELECT e.trigger_name
                  FROM expected_triggers e JOIN tables t ON t.name = e.table_name
                  WHERE NOT EXISTS (SELECT 1 FROM pg_trigger tg
                                    WHERE tg.tgrelid = t.oid AND tg.tgname = e.trigger_name AND tg.tgenabled <> 'D'
                                      AND tg.tgdeferrable = e.deferred AND tg.tginitdeferred = e.deferred)
                  ORDER BY e.trigger_name),
            ARRAY(SELECT p.table_name || COALESCE('.' || p.column_name, '') || ':' || p.privilege
                         || CASE WHEN p.granted THEN ':missing' ELSE ':unexpected' END
                  FROM privilege_probes p
                  WHERE p.actual <> p.granted
                  ORDER BY 1),
            (SELECT has_table_privilege(t.oid, 'SELECT') FROM tables t WHERE t.name = '__EFMigrationsHistory'),
            COALESCE((SELECT has_table_privilege(t.oid, 'SELECT') FROM tables t WHERE t.name = 'cash_sessions'), false)
        """;

    /// <summary>Run only when the role can read the table (otherwise the deployment findings already explain why).</summary>
    internal const string OpenCashSessionsSql = "SELECT count(*) FROM pos.cash_sessions WHERE status = 'OPEN'";

    private readonly NpgsqlDataSource _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly ILogger<DatabaseHealthCheck> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<DatabaseHealthReport> CheckAsync(CancellationToken ct)
    {
        var findings = new List<DatabaseHealthFinding>();
        CatalogFacts facts;
        DeploymentFacts deployment;
        try
        {
            (facts, deployment) = await ReadFactsAsync(ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (Classify(exception, ct, DatabaseHealthCheckKind.Privileges) is { } failure)
        {
            LogCheckFailed(_logger, exception, failure.Check);
            findings.Add(new DatabaseHealthFinding(failure.Check, DatabaseHealthSeverity.Failure));
            return new DatabaseHealthReport(failure.Status, findings, [], []);
        }

        Evaluate(facts, findings);
        Evaluate(deployment, findings);

        IReadOnlyList<string> pending = [];
        IReadOnlyList<string> unknown = [];
        if (deployment.CanCompareMigrations)
        {
            try
            {
                var shipped = _context.Database.GetMigrations().ToList();
                var applied = (await _context.Database.GetAppliedMigrationsAsync(ct).ConfigureAwait(false)).ToList();
                pending = [.. shipped.Except(applied, StringComparer.Ordinal)];
                unknown = [.. applied.Except(shipped, StringComparer.Ordinal)];
                if (pending.Count > 0 || unknown.Count > 0)
                {
                    findings.Add(new DatabaseHealthFinding(DatabaseHealthCheckKind.Migrations, DatabaseHealthSeverity.Failure,
                        new Dictionary<string, object> { ["pending"] = pending.Count, ["unknown"] = unknown.Count }));
                }
            }
            catch (Exception exception) when (Classify(exception, ct, DatabaseHealthCheckKind.MigrationHistoryAccess) is { } failure)
            {
                LogCheckFailed(_logger, exception, failure.Check);
                findings.Add(new DatabaseHealthFinding(failure.Check, DatabaseHealthSeverity.Failure));
                return new DatabaseHealthReport(failure.Status, findings, [], []);
            }
        }

        return new DatabaseHealthReport(StatusOf(findings, pending, unknown), findings, pending, unknown);
    }

    /// <summary>Pure evaluation of the catalog facts (unit-testable without a server).</summary>
    internal static void Evaluate(CatalogFacts facts, List<DatabaseHealthFinding> findings)
    {
        if (facts.ServerVersionNum < MinimumServerVersion)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.ServerVersion, "serverVersionNum", facts.ServerVersionNum));
        }

        if (!string.Equals(facts.Encoding, "UTF8", StringComparison.Ordinal))
        {
            findings.Add(Failure(DatabaseHealthCheckKind.Encoding, "encoding", facts.Encoding));
        }

        if (!string.Equals(facts.LocaleProvider, RequiredLocaleProvider, StringComparison.Ordinal)
            || !string.Equals(facts.Locale, RequiredLocale, StringComparison.Ordinal)
            || IsByteCtype(facts.CharacterType))
        {
            findings.Add(new DatabaseHealthFinding(DatabaseHealthCheckKind.Collation, DatabaseHealthSeverity.Failure,
                new Dictionary<string, object>
                {
                    ["localeProvider"] = facts.LocaleProvider,
                    ["locale"] = facts.Locale ?? string.Empty,
                    ["ctype"] = facts.CharacterType,
                }));
        }

        if (!string.Equals(facts.CurrentUser, ApplicationRole, StringComparison.Ordinal) || facts.IsSuperuser)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.ApplicationRole, "currentUser", facts.CurrentUser));
        }

        if (!string.Equals(facts.TimeZone, "UTC", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(facts.TimeZone, "Etc/UTC", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(Failure(DatabaseHealthCheckKind.SessionTimeZone, "timeZone", facts.TimeZone));
        }

        if (!facts.HasTrigramInExt)
        {
            findings.Add(new DatabaseHealthFinding(DatabaseHealthCheckKind.TrigramExtension, DatabaseHealthSeverity.Failure));
        }

        if (facts.OpenCashSessions is > 1)
        {
            findings.Add(new DatabaseHealthFinding(DatabaseHealthCheckKind.OpenCashSessions, DatabaseHealthSeverity.Warning,
                new Dictionary<string, object> { ["openSessions"] = facts.OpenCashSessions.Value }));
        }
    }

    /// <summary>
    /// Pure evaluation of the deployment facts: a missing trigger or a wrong privilege means routines.sql / grants.sql
    /// did not run (or were undone) after the migrations — refuse to run and ask for the deployer to be re-run, rather
    /// than let the app start without the database-level guards (review A2/C3). Unreadable migration history is its own
    /// finding (A7), not a connection problem.
    /// </summary>
    internal static void Evaluate(DeploymentFacts facts, List<DatabaseHealthFinding> findings)
    {
        if (!facts.HasPosSchemaUsage)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.Privileges, "missing", "pos:USAGE"));
        }
        else if (facts.PrivilegeViolations.Count > 0)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.Privileges, "violations", string.Join(",", facts.PrivilegeViolations)));
        }

        if (facts.MissingTriggers.Count > 0)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.SchemaRoutines, "missing", string.Join(",", facts.MissingTriggers)));
        }

        if (facts.HasPosSchemaUsage && facts.CanReadMigrationHistory == false)
        {
            findings.Add(Failure(DatabaseHealthCheckKind.MigrationHistoryAccess, "missing", "__EFMigrationsHistory:SELECT"));
        }
    }

    /// <summary>
    /// A C/POSIX libc LC_CTYPE: PostgreSQL 17's pg_trgm then treats every non-ASCII character as a non-word character, so
    /// Arabic names yield no trigrams and the search indexes cannot serve them (D16).
    /// </summary>
    private static bool IsByteCtype(string ctype)
        => string.Equals(ctype, "C", StringComparison.Ordinal) || string.Equals(ctype, "POSIX", StringComparison.Ordinal);

    internal static DatabaseHealthStatus StatusOf(
        IReadOnlyList<DatabaseHealthFinding> findings, IReadOnlyList<string> pending, IReadOnlyList<string> unknown)
    {
        var configurationFailure = findings.Any(finding =>
            finding.Severity == DatabaseHealthSeverity.Failure && finding.Check != DatabaseHealthCheckKind.Migrations);
        return configurationFailure ? DatabaseHealthStatus.ConfigurationFailure
            : unknown.Count > 0 ? DatabaseHealthStatus.UnknownMigrationsApplied
            : pending.Count > 0 ? DatabaseHealthStatus.MigrationsPending
            : DatabaseHealthStatus.Healthy;
    }

    private async Task<(CatalogFacts Catalog, DeploymentFacts Deployment)> ReadFactsAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        var connection = await _dataSource.OpenConnectionAsync(timeout.Token).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var catalog = await ReadSingleRowAsync(connection, CatalogSql, reader => new CatalogFacts(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetBoolean(6),
                reader.GetString(7),
                reader.GetBoolean(8),
                null), timeout.Token).ConfigureAwait(false);

            var (deployment, canCountSessions) = await ReadSingleRowAsync(connection, DeploymentSql, reader => (new DeploymentFacts(
                reader.GetBoolean(0),
                reader.GetFieldValue<string[]>(1),
                reader.GetFieldValue<string[]>(2),
                reader.IsDBNull(3) ? null : reader.GetBoolean(3)), reader.GetBoolean(4)), timeout.Token).ConfigureAwait(false);

            if (deployment.HasPosSchemaUsage && canCountSessions)
            {
                var open = await ReadSingleRowAsync(connection, OpenCashSessionsSql, reader => reader.GetInt64(0), timeout.Token)
                    .ConfigureAwait(false);
                catalog = catalog with { OpenCashSessions = open };
            }

            return (catalog, deployment);
        }
    }

    private static async Task<T> ReadSingleRowAsync<T>(NpgsqlConnection connection, string sql, Func<NpgsqlDataReader, T> read, CancellationToken ct)
    {
        var command = new NpgsqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    throw new InvalidOperationException("The health-check query returned no row.");
                }

                return read(reader);
            }
        }
    }

    /// <summary>
    /// Unreachable/timeout → Unavailable; missing credential, rejected login or catalog errors → configuration. A
    /// permission error (42501) is reported under <paramref name="permissionCheck"/> — the object the step reads — not
    /// as a connection problem (review A7): the server answered, the deployment is incomplete.
    /// </summary>
    private static (DatabaseHealthStatus Status, DatabaseHealthCheckKind Check)? Classify(
        Exception exception, CancellationToken ct, DatabaseHealthCheckKind permissionCheck)
    {
        if (ct.IsCancellationRequested)
        {
            return null;
        }

        return exception switch
        {
            DatabaseCredentialUnavailableException => (DatabaseHealthStatus.ConfigurationFailure, DatabaseHealthCheckKind.Credentials),
            PostgresException { SqlState: PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification }
                => (DatabaseHealthStatus.ConfigurationFailure, DatabaseHealthCheckKind.Credentials),
            PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName } => (DatabaseHealthStatus.ConfigurationFailure, DatabaseHealthCheckKind.Connection),
            PostgresException { SqlState: PostgresErrorCodes.InsufficientPrivilege } => (DatabaseHealthStatus.ConfigurationFailure, permissionCheck),
            PostgresException postgres when postgres.SqlState.StartsWith("08", StringComparison.Ordinal) || postgres.IsTransient
                => (DatabaseHealthStatus.Unavailable, DatabaseHealthCheckKind.Connection),
            PostgresException => (DatabaseHealthStatus.ConfigurationFailure, DatabaseHealthCheckKind.Connection),
            NpgsqlException or SocketException or TimeoutException or OperationCanceledException
                => (DatabaseHealthStatus.Unavailable, DatabaseHealthCheckKind.Connection),
            InvalidOperationException { InnerException: NpgsqlException } => (DatabaseHealthStatus.Unavailable, DatabaseHealthCheckKind.Connection),
            _ => null,
        };
    }

    private static DatabaseHealthFinding Failure(DatabaseHealthCheckKind check, string key, object value)
        => new(check, DatabaseHealthSeverity.Failure, new Dictionary<string, object> { [key] = value });

    [LoggerMessage(EventId = 2101, Level = LogLevel.Warning, Message = "Database health check {HealthCheck} failed")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, DatabaseHealthCheckKind healthCheck);

    /// <summary>The values read by <see cref="CatalogSql"/>.</summary>
    /// <param name="ServerVersionNum"><c>server_version_num</c>.</param>
    /// <param name="Encoding">The current database's encoding name.</param>
    /// <param name="LocaleProvider"><c>pg_database.datlocprovider</c>: <c>b</c> builtin, <c>c</c> libc, <c>i</c> ICU.</param>
    /// <param name="Locale"><c>pg_database.datlocale</c> (null for libc).</param>
    /// <param name="CharacterType"><c>pg_database.datctype</c>, the libc LC_CTYPE (used by pg_trgm).</param>
    /// <param name="CurrentUser">The session role.</param>
    /// <param name="IsSuperuser">Whether the session role is a superuser.</param>
    /// <param name="TimeZone">The session TimeZone setting.</param>
    /// <param name="HasTrigramInExt">pg_trgm is installed in schema <c>ext</c>.</param>
    /// <param name="OpenCashSessions">OPEN cash sessions; null when not readable.</param>
    internal sealed record CatalogFacts(
        int ServerVersionNum,
        string Encoding,
        string LocaleProvider,
        string? Locale,
        string CharacterType,
        string CurrentUser,
        bool IsSuperuser,
        string TimeZone,
        bool HasTrigramInExt,
        long? OpenCashSessions);

    /// <summary>The values read by <see cref="DeploymentSql"/>.</summary>
    /// <param name="HasPosSchemaUsage">USAGE on schema <c>pos</c> (granted by grants.sql step 2).</param>
    /// <param name="MissingTriggers">Canonical routines.sql triggers that are absent, disabled or wrongly deferred.</param>
    /// <param name="PrivilegeViolations"><c>table[.column]:PRIVILEGE:missing|unexpected</c> probes that disagree with §5.</param>
    /// <param name="CanReadMigrationHistory">SELECT on the history table; null when the table does not exist.</param>
    internal sealed record DeploymentFacts(
        bool HasPosSchemaUsage,
        IReadOnlyList<string> MissingTriggers,
        IReadOnlyList<string> PrivilegeViolations,
        bool? CanReadMigrationHistory)
    {
        /// <summary>The applied migrations can be read (EF treats a missing history table as "nothing applied").</summary>
        public bool CanCompareMigrations => HasPosSchemaUsage && CanReadMigrationHistory != false;
    }
}
