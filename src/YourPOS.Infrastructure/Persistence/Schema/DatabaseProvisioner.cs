using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;

namespace YourPOS.Infrastructure.Persistence.Schema;

/// <summary>
/// DEVELOPMENT / TEST ONLY: steps 1–3 of the bootstrap sequence documented in <c>roles-bootstrap.sql</c> (DATABASE.md §15,
/// docs/DEVELOPMENT-DATABASE.md §3), as a superuser over Npgsql. Customer machines are provisioned by the installer
/// (Phase 18), never by this class. The two bootstrap scripts are passed in (they are not embedded or shipped; the
/// integration-test project copies them to its output <c>sql/</c> folder). Internal (review C4): superuser provisioning is
/// not part of the shipped public surface; the test projects reach it through InternalsVisibleTo.
/// </summary>
internal static partial class DatabaseProvisioner
{
    /// <summary>
    /// (1) roles-bootstrap.sql with the three passwords bound as parameters in the same transaction (statement and error
    /// logging disabled first); (2) <c>CREATE DATABASE … OWNER yourpos_owner TEMPLATE template0 ENCODING 'UTF8'</c> when
    /// missing; (3) database-bootstrap.sql connected to the new database. Idempotent.
    /// </summary>
    /// <param name="superuserConnectionString">A superuser connection (any maintenance database).</param>
    /// <param name="databaseName">Lower-case identifier, e.g. <c>yourpos</c> or a per-test database.</param>
    /// <param name="passwords">The role passwords; never logged.</param>
    /// <param name="rolesBootstrapSql">Contents of <c>roles-bootstrap.sql</c>.</param>
    /// <param name="databaseBootstrapSql">Contents of <c>database-bootstrap.sql</c>.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task ProvisionAsync(
        string superuserConnectionString,
        string databaseName,
        DatabaseRolePasswords passwords,
        string rolesBootstrapSql,
        string databaseBootstrapSql,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(superuserConnectionString);
        ArgumentNullException.ThrowIfNull(passwords);
        ArgumentException.ThrowIfNullOrWhiteSpace(rolesBootstrapSql);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseBootstrapSql);
        if (!DatabaseIdentifier().IsMatch(databaseName ?? string.Empty))
        {
            throw new ArgumentException("Database names are lower-case identifiers ([a-z_][a-z0-9_]{0,62}).", nameof(databaseName));
        }

        var admin = new NpgsqlConnection(superuserConnectionString);
        await using (admin.ConfigureAwait(false))
        {
            await admin.OpenAsync(ct).ConfigureAwait(false);
            await BootstrapRolesAsync(admin, passwords, rolesBootstrapSql, ct).ConfigureAwait(false);
            await CreateDatabaseIfMissingAsync(admin, databaseName!, ct).ConfigureAwait(false);
        }

        var target = new NpgsqlConnectionStringBuilder(superuserConnectionString) { Database = databaseName, Pooling = false };
        var connection = new NpgsqlConnection(target.ConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(ct).ConfigureAwait(false);
            await DatabaseSchemaDeployer.ExecuteScriptAsync(connection, databaseBootstrapSql, ct).ConfigureAwait(false);
        }
    }

    private static async Task BootstrapRolesAsync(NpgsqlConnection connection, DatabaseRolePasswords passwords, string script, CancellationToken ct)
    {
        var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            await ExecuteAsync(connection, transaction,
                "SET LOCAL log_statement = 'none'; SET LOCAL log_min_error_statement = 'panic'; SET LOCAL log_error_verbosity = 'terse'",
                null, ct).ConfigureAwait(false);
            await ExecuteAsync(connection, transaction,
                "SELECT set_config('yourpos.bootstrap_owner_password', @owner, true), "
                + "set_config('yourpos.bootstrap_app_password', @app, true), "
                + "set_config('yourpos.bootstrap_backup_password', @backup, true)",
                parameters =>
                {
                    parameters.AddWithValue("owner", NpgsqlDbType.Text, passwords.Owner);
                    parameters.AddWithValue("app", NpgsqlDbType.Text, passwords.App);
                    parameters.AddWithValue("backup", NpgsqlDbType.Text, passwords.Backup);
                },
                ct).ConfigureAwait(false);
            await ExecuteAsync(connection, transaction, script, null, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
    }

    private static async Task CreateDatabaseIfMissingAsync(NpgsqlConnection connection, string databaseName, CancellationToken ct)
    {
        var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", connection);
        await using (exists.ConfigureAwait(false))
        {
            exists.Parameters.AddWithValue("name", NpgsqlDbType.Text, databaseName);
            if ((bool)(await exists.ExecuteScalarAsync(ct).ConfigureAwait(false))!)
            {
                return;
            }
        }

        // CREATE DATABASE cannot run in a transaction or take parameters; the name is a validated identifier.
        var create = new NpgsqlCommand(
            $"CREATE DATABASE \"{databaseName}\" OWNER yourpos_owner TEMPLATE template0 ENCODING 'UTF8'", connection);
        await using (create.ConfigureAwait(false))
        {
            await create.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Action<NpgsqlParameterCollection>? bind, CancellationToken ct)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        await using (command.ConfigureAwait(false))
        {
            bind?.Invoke(command.Parameters);
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatabaseIdentifier();
}

/// <summary>The three YourPOS role passwords (dev/test provisioning). <see cref="ToString"/> never reveals them.</summary>
public sealed record DatabaseRolePasswords(string Owner, string App, string Backup)
{
    public override string ToString() => "DatabaseRolePasswords { *** }";
}
