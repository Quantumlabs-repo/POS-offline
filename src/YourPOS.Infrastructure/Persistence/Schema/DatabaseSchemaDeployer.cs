using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace YourPOS.Infrastructure.Persistence.Schema;

/// <summary>
/// The "after every migration-bundle run" sequence (DATABASE.md §12, §13; Phase 2 decision 7), as one reusable unit for
/// the integration-test fixture, the dev tooling and later the installer/upgrader/restore: EF <c>MigrateAsync</c> as
/// <c>yourpos_owner</c>, then <c>routines.sql</c>, then <c>grants.sql</c>, each script in its own transaction. Never
/// used by the running app (the app never migrates, D16). The owner connection string is never logged.
/// </summary>
public sealed partial class DatabaseSchemaDeployer(ILogger<DatabaseSchemaDeployer>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<DatabaseSchemaDeployer>.Instance;

    /// <param name="ownerConnectionString">A <c>yourpos_owner</c> connection to the target database.</param>
    /// <param name="ct">Cancels before COMMIT only.</param>
    public async Task<SchemaDeploymentResult> DeployAsync(string ownerConnectionString, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerConnectionString);

        IReadOnlyList<string> applied;
        var context = new PosDbContext(PosDbContextOptions.Create(ownerConnectionString));
        await using (context.ConfigureAwait(false))
        {
            var before = (await context.Database.GetAppliedMigrationsAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
            await context.Database.MigrateAsync(ct).ConfigureAwait(false);
            applied = [.. context.Database.GetMigrations().Where(migration => !before.Contains(migration))];
        }

        var notices = new List<string>();
        var connection = new NpgsqlConnection(ownerConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            connection.Notice += (_, args) =>
            {
                notices.Add($"{args.Notice.Severity}: {args.Notice.MessageText}");
                LogNotice(_logger, args.Notice.Severity, args.Notice.MessageText);
            };
            await connection.OpenAsync(ct).ConfigureAwait(false);
            await ExecuteScriptAsync(connection, SqlArtifacts.Routines, ct).ConfigureAwait(false);
            await ExecuteScriptAsync(connection, SqlArtifacts.Grants, ct).ConfigureAwait(false);
        }

        LogDeployed(_logger, applied.Count);
        return new SchemaDeploymentResult(applied, notices);
    }

    /// <summary>Runs a whole script (no parameters, no psql meta-commands) as ONE transaction.</summary>
    internal static async Task ExecuteScriptAsync(NpgsqlConnection connection, string script, CancellationToken ct)
    {
        var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var command = new NpgsqlCommand(script, connection, transaction);
            await using (command.ConfigureAwait(false))
            {
                await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning, Message = "Schema deployment notice ({Severity}): {Notice}")]
    private static partial void LogNotice(ILogger logger, string severity, string notice);

    [LoggerMessage(EventId = 2202, Level = LogLevel.Information, Message = "Database schema deployed: {AppliedCount} migration(s) applied, routines.sql and grants.sql executed")]
    private static partial void LogDeployed(ILogger logger, int appliedCount);
}

/// <param name="AppliedMigrations">Migrations applied by this run (empty when the schema was current).</param>
/// <param name="Notices">Server notices/warnings raised by routines.sql and grants.sql (e.g. an unclassified table).</param>
public sealed record SchemaDeploymentResult(IReadOnlyList<string> AppliedMigrations, IReadOnlyList<string> Notices);
