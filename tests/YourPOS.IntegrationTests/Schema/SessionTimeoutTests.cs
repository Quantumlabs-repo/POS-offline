using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using YourPOS.Application.Abstractions;
using YourPOS.Infrastructure;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Credentials;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>
/// Review B8: every app session carries <c>lock_timeout</c> and <c>idle_in_transaction_session_timeout</c> from
/// <c>DatabaseOptions</c>, so a stuck transaction cannot freeze the checkout indefinitely.
/// </summary>
public sealed class SessionTimeoutTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task App_sessions_carry_the_default_timeouts()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = CreateServices(db, []);
        await using var scope = services.CreateAsyncScope();
        var connection = await scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync(Ct);
        await using (connection)
        {
            (await connection.ScalarAsync<string>("SHOW lock_timeout")).ShouldBe("5s");
            (await connection.ScalarAsync<string>("SHOW idle_in_transaction_session_timeout")).ShouldBe("1min");
            (await connection.ScalarAsync<string>("SELECT current_user::text")).ShouldBe(PostgresFixture.AppRole);
        }
    }

    [Fact]
    public async Task Timeouts_survive_the_pool_reset_of_a_reused_connection()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = CreateServices(db, new() { ["Database:LockTimeoutSeconds"] = "3", ["Database:MaxPoolSize"] = "1" });
        var dataSource = services.GetRequiredService<NpgsqlDataSource>();

        int firstPid;
        await using (var first = await dataSource.OpenConnectionAsync(Ct))
        {
            firstPid = await first.ScalarAsync<int>("SELECT pg_backend_pid()");
            await first.ExecAsync("SET lock_timeout = '1min'");
        }

        // Same physical connection (pool of one); the pool's reset returns it to the startup-packet defaults.
        await using var second = await dataSource.OpenConnectionAsync(Ct);
        (await second.ScalarAsync<int>("SELECT pg_backend_pid()")).ShouldBe(firstPid);
        (await second.ScalarAsync<string>("SHOW lock_timeout")).ShouldBe("3s");
    }

    [Fact]
    public async Task A_blocked_row_lock_fails_with_lock_not_available_within_the_configured_timeout()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = CreateServices(db, new() { ["Database:LockTimeoutSeconds"] = "1" });

        // A stuck holder: an open owner transaction keeps the SALE counter row locked.
        await using var holder = await db.OpenOwnerAsync();
        await using var holderTransaction = await holder.BeginTransactionAsync(Ct);
        await using (var lockRow = new NpgsqlCommand(
            "SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE' FOR UPDATE", holder, holderTransaction))
        {
            await lockRow.ExecuteScalarAsync(Ct);
        }

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        var stopwatch = Stopwatch.StartNew();

        var exception = await Should.ThrowAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(
            "SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE' FOR UPDATE", Ct));

        stopwatch.Stop();
        exception.SqlState.ShouldBe(PostgresErrorCodes.LockNotAvailable);

        // lock_timeout = 1 s; the generous upper bound only guards against "waited for the 30 s command timeout".
        stopwatch.Elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(900));
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));

        await holderTransaction.RollbackAsync(Ct);
    }

    [Fact]
    public async Task An_idle_transaction_is_ended_by_the_server_and_releases_its_locks()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var services = CreateServices(db, new() { ["Database:IdleInTransactionTimeoutSeconds"] = "1" });
        var dataSource = services.GetRequiredService<NpgsqlDataSource>();

        // Raw BEGIN (no NpgsqlTransaction object): the server will kill this backend. Disposed explicitly below, after
        // the client has observed the termination (otherwise the pool reset would trip over it).
        var idle = await dataSource.OpenConnectionAsync(Ct);
        var idlePid = await idle.ScalarAsync<int>("SELECT pg_backend_pid()");
        await idle.ExecAsync("BEGIN; SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE' FOR UPDATE");

        // Observe the server terminating the idle backend (bounded poll; no fixed sleep decides the outcome).
        await using var observer = await db.OpenSuperuserAsync();
        var deadline = Stopwatch.StartNew();
        while (await observer.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE pid = @pid", new { pid = idlePid }) > 0)
        {
            deadline.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30), "The idle-in-transaction backend was not terminated.");
            await Task.Delay(50, Ct);
        }

        // The client learns it on its next use: the server's FATAL 25P03, and the connection is dropped from the pool.
        var terminated = await Should.ThrowAsync<NpgsqlException>(() => idle.ExecAsync("SELECT 1"));
        if (terminated is PostgresException postgresError)
        {
            postgresError.SqlState.ShouldBe("25P03"); // idle_in_transaction_session_timeout
        }

        await idle.DisposeAsync();

        // The counter row is free again: a NOWAIT probe succeeds.
        await using var probe = await db.OpenOwnerAsync();
        await using var probeTransaction = await probe.BeginTransactionAsync(Ct);
        await using var nowait = new NpgsqlCommand(
            "SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE' FOR UPDATE NOWAIT", probe, probeTransaction);
        (await nowait.ExecuteScalarAsync(Ct)).ShouldNotBeNull();
    }

    /// <summary>The real Infrastructure container as <c>yourpos_app</c> with extra <c>Database:*</c> settings.</summary>
    private ServiceProvider CreateServices(TestDatabase db, Dictionary<string, string?> overrides)
    {
        var (host, port) = postgres.Endpoint;
        var values = new Dictionary<string, string?>
        {
            ["Database:Host"] = host,
            ["Database:Port"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Database"] = db.Name,
            ["Database:Username"] = PostgresFixture.AppRole,
        };
        foreach (var (key, value) in overrides)
        {
            values[key] = value;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ICurrentUser>(new TestCurrentUser());
        services.AddSingleton<IDatabaseCredentialProvider>(new FixedCredentialProvider(postgres.PasswordOf(PostgresFixture.AppRole)));
        services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new DevelopmentEnvironment());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed class FixedCredentialProvider(string password) : IDatabaseCredentialProvider
    {
        public string GetPassword(DatabaseCredentialKind kind) => password;
    }

    private sealed class DevelopmentEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "YourPOS.IntegrationTests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
