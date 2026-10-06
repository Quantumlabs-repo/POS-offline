using System.Security.Cryptography;
using Npgsql;
using Testcontainers.PostgreSql;
using YourPOS.Infrastructure.Persistence.Schema;
using YourPOS.IntegrationTests.Fixtures;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

// The database tests share one PostgreSQL cluster and the yourpos_app role has CONNECTION LIMIT 10 (DATABASE.md §13);
// the locking tests are timing-based. Running the classes sequentially keeps both deterministic.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>
/// One disposable <c>postgres:17</c> container per test run (DATABASE.md §15). Docker is a developer/CI dependency only,
/// never a customer one. When Docker is unreachable the database tests are skipped with the reason, unless
/// <c>YOURPOS_REQUIRE_DOCKER=1</c> (set it in CI) turns that into a failure.
/// <para>
/// Provisioning mirrors production exactly (Phase 2 decision 7): <see cref="DatabaseProvisioner"/> creates the three
/// roles with random passwords and the template database <c>yourpos_template</c> (database-bootstrap.sql), then
/// <see cref="DatabaseSchemaDeployer"/> migrates it as <c>yourpos_owner</c> and runs routines.sql and grants.sql. Each
/// test gets its own clone (<c>CREATE DATABASE … TEMPLATE yourpos_template</c>, <see cref="CreateDatabaseAsync"/>), so
/// tests never re-migrate and never see each other's rows. Business operations run as <c>yourpos_app</c>; the owner and
/// superuser connections are for setup and assertions only.
/// </para>
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:17";
    public const string RequireDockerVariable = "YOURPOS_REQUIRE_DOCKER";
    public const string TemplateDatabase = "yourpos_template";
    public const string OwnerRole = "yourpos_owner";
    public const string AppRole = "yourpos_app";
    public const string BackupRole = "yourpos_backup";

    private const string PasswordAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";

    private readonly SemaphoreSlim _cloneLock = new(1, 1);
    private PostgreSqlContainer? _container;
    private int _databaseCounter;

    /// <summary>Superuser connection string to the container's maintenance database; test-only.</summary>
    public string ConnectionString =>
        _container?.GetConnectionString() ?? throw new InvalidOperationException("The PostgreSQL container is not running.");

    public string? UnavailableReason { get; private set; }

    /// <summary>The role passwords generated for this run (never logged).</summary>
    public DatabaseRolePasswords Passwords { get; } = new(NewPassword(), NewPassword(), NewPassword());

    /// <summary>What the template deployment applied and noticed (grants.sql must raise no warnings).</summary>
    public SchemaDeploymentResult? TemplateDeployment { get; private set; }

    public string RolesBootstrapSql { get; } = ReadSql("roles-bootstrap.sql");

    public string DatabaseBootstrapSql { get; } = ReadSql("database-bootstrap.sql");

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(Image).Build();
            await _container.StartAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception ex) when (!IsDockerRequired())
        {
            UnavailableReason = $"Docker/Testcontainers unavailable ({ex.GetType().Name}: {ex.Message}). Set {RequireDockerVariable}=1 to fail instead of skip.";
            if (_container is not null)
            {
                await _container.DisposeAsync();
                _container = null;
            }

            return;
        }

        var ct = TestContext.Current.CancellationToken;
        await DatabaseProvisioner.ProvisionAsync(ConnectionString, TemplateDatabase, Passwords, RolesBootstrapSql, DatabaseBootstrapSql, ct);
        TemplateDeployment = await new DatabaseSchemaDeployer().DeployAsync(ConnectionStringFor(TemplateDatabase, OwnerRole), ct);
    }

    public async ValueTask DisposeAsync()
    {
        _cloneLock.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Skips the calling test when Docker is not available.</summary>
    public void SkipIfUnavailable()
    {
        if (UnavailableReason is not null)
        {
            Assert.Skip(UnavailableReason);
        }
    }

    /// <summary>
    /// A fresh, fully deployed database cloned from the template. grants.sql is re-run on the clone because
    /// database-level privileges (CONNECT/TEMP) live in the shared catalog and are not copied by CREATE DATABASE.
    /// </summary>
    public async Task<TestDatabase> CreateDatabaseAsync()
    {
        SkipIfUnavailable();
        var ct = TestContext.Current.CancellationToken;
        var name = NextDatabaseName("t");

        // Cloning requires that nobody is connected to the template; serialize clones to be safe.
        await _cloneLock.WaitAsync(ct);
        try
        {
            await ExecuteAsSuperuserAsync($"CREATE DATABASE \"{name}\" TEMPLATE {TemplateDatabase} OWNER {OwnerRole}", ct);
        }
        finally
        {
            _cloneLock.Release();
        }

        var database = new TestDatabase(this, name);
        await using var owner = await database.OpenOwnerAsync();
        await DatabaseSchemaDeployer.ExecuteScriptAsync(owner, YourPOS.Infrastructure.Persistence.Schema.SqlArtifacts.Grants, ct);
        return database;
    }

    /// <summary>
    /// An EMPTY database owned by yourpos_owner (template0, UTF8, builtin C.UTF-8), for the migration tests. With
    /// <paramref name="bootstrapSchemas"/> the dev/test database-bootstrap.sql creates schemas pos and ext first (the
    /// installer path); without it the initial migration must create them itself (Phase 2 decision 8).
    /// </summary>
    public async Task<TestDatabase> CreateEmptyDatabaseAsync(bool bootstrapSchemas)
    {
        SkipIfUnavailable();
        var ct = TestContext.Current.CancellationToken;
        var name = NextDatabaseName("e");
        if (bootstrapSchemas)
        {
            // The provisioner is idempotent for the roles (re-asserts the same passwords) and creates the database.
            await DatabaseProvisioner.ProvisionAsync(ConnectionString, name, Passwords, RolesBootstrapSql, DatabaseBootstrapSql, ct);
        }
        else
        {
            await ExecuteAsSuperuserAsync($"CREATE DATABASE \"{name}\" OWNER {OwnerRole} {DatabaseProvisioner.CreateDatabaseStorageClause}", ct);
        }

        return new TestDatabase(this, name);
    }

    /// <summary>A non-pooled connection string for <paramref name="database"/> as one of the YourPOS roles or the superuser.</summary>
    public string ConnectionStringFor(string database, string role)
    {
        var builder = new NpgsqlConnectionStringBuilder(ConnectionString)
        {
            Database = database,
            Pooling = false,
            Timezone = "UTC",
        };

        if (role != builder.Username)
        {
            builder.Username = role;
            builder.Password = PasswordOf(role);
        }

        return builder.ConnectionString;
    }

    public (string Host, int Port) Endpoint
    {
        get
        {
            var builder = new NpgsqlConnectionStringBuilder(ConnectionString);
            return (builder.Host!, builder.Port);
        }
    }

    public string SuperuserName => new NpgsqlConnectionStringBuilder(ConnectionString).Username!;

    public string PasswordOf(string role) => role switch
    {
        OwnerRole => Passwords.Owner,
        AppRole => Passwords.App,
        BackupRole => Passwords.Backup,
        _ => new NpgsqlConnectionStringBuilder(ConnectionString).Password!,
    };

    internal async Task DropDatabaseAsync(string name)
    {
        if (_container is null)
        {
            return;
        }

        await ExecuteAsSuperuserAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", CancellationToken.None);
    }

    private async Task ExecuteAsSuperuserAsync(string sql, CancellationToken ct)
    {
        var builder = new NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private string NextDatabaseName(string prefix) => $"yourpos_{prefix}{Interlocked.Increment(ref _databaseCounter):D4}";

    private static string NewPassword() => RandomNumberGenerator.GetString(PasswordAlphabet, 32);

    private static string ReadSql(string fileName) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", fileName));

    private static bool IsDockerRequired() => Environment.GetEnvironmentVariable(RequireDockerVariable) == "1";
}
