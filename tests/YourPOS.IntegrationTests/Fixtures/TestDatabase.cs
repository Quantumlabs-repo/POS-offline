using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using YourPOS.Application;
using YourPOS.Application.Abstractions;
using YourPOS.Infrastructure;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>One per-test database (a template clone or an empty database) with role-specific access helpers.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly PostgresFixture _fixture;
    private readonly List<ServiceProvider> _providers = [];

    internal TestDatabase(PostgresFixture fixture, string name)
    {
        _fixture = fixture;
        Name = name;
    }

    public string Name { get; }

    public PostgresFixture Fixture => _fixture;

    public string OwnerConnectionString => _fixture.ConnectionStringFor(Name, PostgresFixture.OwnerRole);

    public string AppConnectionString => _fixture.ConnectionStringFor(Name, PostgresFixture.AppRole);

    public string SuperuserConnectionString => _fixture.ConnectionStringFor(Name, _fixture.SuperuserName);

    public Task<NpgsqlConnection> OpenOwnerAsync() => OpenAsync(OwnerConnectionString);

    public Task<NpgsqlConnection> OpenAppAsync() => OpenAsync(AppConnectionString);

    public Task<NpgsqlConnection> OpenSuperuserAsync() => OpenAsync(SuperuserConnectionString);

    /// <summary>An owner-role context (schema assertions, migrations); never used for business operations.</summary>
    public PosDbContext CreateOwnerContext() => new(PosDbContextOptions.Create(OwnerConnectionString));

    /// <summary>
    /// The real Infrastructure container (<c>AddInfrastructure</c>, Development) pointed at this database as
    /// <paramref name="username"/> (default <c>yourpos_app</c>), with a fake clock and a fixed current user.
    /// Disposed with the database.
    /// </summary>
    public ServiceProvider CreateServices(FakeClock? clock = null, ICurrentUser? currentUser = null, string username = PostgresFixture.AppRole, string? password = null)
        => Build(clock, currentUser ?? new TestCurrentUser(), username, password, withApplication: false);

    /// <summary>
    /// The full application container (<c>AddApplication</c> + <c>AddInfrastructure</c>, Development, Full license) as
    /// <c>yourpos_app</c>: the real dispatcher and pipeline over real PostgreSQL, with the real session context as the
    /// current user. The password hasher is the production PBKDF2 implementation at a reduced iteration count (speed).
    /// </summary>
    public ServiceProvider CreateApplicationServices(FakeClock? clock = null)
        => Build(clock, null, PostgresFixture.AppRole, null, withApplication: true);

    private ServiceProvider Build(FakeClock? clock, ICurrentUser? currentUser, string username, string? password, bool withApplication)
    {
        var (host, port) = _fixture.Endpoint;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Host"] = host,
            ["Database:Port"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Database"] = Name,
            ["Database:Username"] = username,
            ["Database:MaxPoolSize"] = "8",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock>(clock ?? new FakeClock());
        if (currentUser is not null)
        {
            services.AddSingleton(currentUser);
        }

        if (withApplication)
        {
            services.AddApplication();
            services.AddSingleton<YourPOS.Application.Abstractions.Identity.IPasswordHasher>(new YourPOS.Infrastructure.Security.Pbkdf2PasswordHasher(1_000));
        }

        services.AddSingleton<IDatabaseCredentialProvider>(new FixedCredentialProvider(password ?? _fixture.PasswordOf(username)));
        services.AddInfrastructure(configuration, new IntegrationHostEnvironment());

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        _providers.Add(provider);
        return provider;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in _providers)
        {
            await provider.DisposeAsync();
        }

        await _fixture.DropDatabaseAsync(Name);
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private sealed class FixedCredentialProvider(string password) : IDatabaseCredentialProvider
    {
        public string GetPassword(DatabaseCredentialKind kind) => password;
    }

    private sealed class IntegrationHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "YourPOS.IntegrationTests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

/// <summary>A settable <see cref="IClock"/> (UTC).</summary>
public sealed class FakeClock : IClock
{
    public static readonly DateTimeOffset Start = new(2026, 10, 4, 9, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow { get; set; } = Start;

    public DateTimeOffset Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>The principal for the audit factory: the system principal until <see cref="UserId"/> is set.</summary>
public sealed class TestCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => UserId is not null;

    public bool IsSystem => UserId is null;

    public Guid? UserId { get; set; }

    public Guid? SessionId => UserId is null ? null : SessionValue;

    public Guid SessionValue { get; } = Guid.CreateVersion7();

    public string? Username => UserId is null ? null : "test";

    public bool Has(string permission) => true;
}
