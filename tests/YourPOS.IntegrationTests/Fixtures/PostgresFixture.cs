using Testcontainers.PostgreSql;
using YourPOS.IntegrationTests.Fixtures;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>
/// One disposable <c>postgres:17</c> container per test run (DATABASE.md §15). Docker is a developer/CI dependency only,
/// never a customer one. When Docker is unreachable the database tests are skipped with the reason, unless
/// <c>YOURPOS_REQUIRE_DOCKER=1</c> (set it in CI) turns that into a failure.
/// Phase 2 extends this fixture: migrations, routines.sql/grants.sql, the yourpos_app role and per-class template databases.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:17";
    public const string RequireDockerVariable = "YOURPOS_REQUIRE_DOCKER";

    private PostgreSqlContainer? _container;

    /// <summary>Superuser connection string to the container's database; test-only.</summary>
    public string ConnectionString =>
        _container?.GetConnectionString() ?? throw new InvalidOperationException("The PostgreSQL container is not running.");

    public string? UnavailableReason { get; private set; }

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
        }
    }

    public async ValueTask DisposeAsync()
    {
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

    private static bool IsDockerRequired() => Environment.GetEnvironmentVariable(RequireDockerVariable) == "1";
}
