using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using YourPOS.Application;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>
/// The REAL application container for one <see cref="TestDatabase"/>: <c>AddInfrastructure</c> + <c>AddApplication</c>
/// (dispatcher, full pipeline, <see cref="UserSessionContext"/> as <see cref="ICurrentUser"/>), a <see cref="FakeClock"/>,
/// the Development environment (<c>DevelopmentLicenseState</c> = Full) and the <c>yourpos_app</c> role. Users are real
/// <c>pos.users</c> rows (the ledger and audit FKs need them); signing in begins a session with the role's default
/// permissions (<see cref="PermissionCatalog.DefaultPermissionsFor"/>). Dispose it before the database.
/// </summary>
public sealed class ApplicationHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    internal ApplicationHost(ServiceProvider provider, FakeClock clock)
    {
        _provider = provider;
        Clock = clock;
    }

    public IServiceProvider Services => _provider;

    public FakeClock Clock { get; }

    public IDispatcher Dispatcher => _provider.GetRequiredService<IDispatcher>();

    public UserSessionContext Session => _provider.GetRequiredService<UserSessionContext>();

    public IOverrideGrantStore Grants => _provider.GetRequiredService<IOverrideGrantStore>();

    /// <summary>The signed-in user's id (throws when nobody is signed in).</summary>
    public Guid CurrentUserId => Session.Session?.UserId ?? throw new InvalidOperationException("Nobody is signed in.");

    /// <summary>The first Owner created through this host (created on demand: trg_users_owner_invariant needs one).</summary>
    public User? Owner { get; private set; }

    /// <summary>
    /// Creates a real user row for <paramref name="role"/>. A non-Owner user first gets an Owner row created if this host
    /// has none yet (trg_users_owner_invariant: at least one active Owner whenever users exist).
    /// </summary>
    public async Task<User> AddUserAsync(SystemRole role, string? username = null)
    {
        if (role != SystemRole.Owner && Owner is null)
        {
            Owner = await _provider.AddUserAsync("owner", SystemRoles.OwnerId);
        }

        var user = await _provider.AddUserAsync(username ?? role.ToString().ToLowerInvariant(), RoleIdOf(role));
        Owner ??= role == SystemRole.Owner ? user : null;
        return user;
    }

    /// <summary>Ends any active session and begins one for <paramref name="user"/> with the default permissions of <paramref name="role"/>.</summary>
    public UserSession SignIn(User user, SystemRole role)
    {
        ArgumentNullException.ThrowIfNull(user);
        Session.EndSession();
        return Session.BeginSession(user.Id, Guid.CreateVersion7(), user.Username.Value, PermissionCatalog.DefaultPermissionsFor(role));
    }

    /// <summary>Creates a user for <paramref name="role"/> and signs in as them.</summary>
    public async Task<User> SignInAsNewAsync(SystemRole role, string? username = null)
    {
        var user = await AddUserAsync(role, username);
        SignIn(user, role);
        return user;
    }

    /// <summary>A step-up grant (approver = requester) for <typeparamref name="TCommand"/>, valid for 60 s on the fake clock. Returns the grant id to put on the command.</summary>
    public Guid GrantStepUp<TCommand>(string permission)
    {
        var userId = CurrentUserId;
        var id = Guid.CreateVersion7();
        Grants.Add(new OverrideGrant(id, OverrideGrantKind.StepUp, permission, typeof(TCommand).Name, userId, userId, Clock.UtcNow.AddSeconds(60)));
        return id;
    }

    public Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command)
        => Dispatcher.SendAsync(command, TestContext.Current.CancellationToken);

    public Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query)
        => Dispatcher.QueryAsync(query, TestContext.Current.CancellationToken);

    /// <summary>Dispatches and asserts success; returns the value.</summary>
    public async Task<TResult> SendOkAsync<TResult>(ICommand<TResult> command)
    {
        var result = await SendAsync(command);
        result.IsSuccess.ShouldBeTrue(Describe(result));
        return result.Value;
    }

    /// <summary>Queries and asserts success; returns the value.</summary>
    public async Task<TResult> QueryOkAsync<TResult>(IQuery<TResult> query)
    {
        var result = await QueryAsync(query);
        result.IsSuccess.ShouldBeTrue(Describe(result));
        return result.Value;
    }

    /// <summary>The failure of <paramref name="result"/> plus the last exception the pipeline logged (for Unexpected failures).</summary>
    public string Describe(Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return $"{result.Error} {_provider.GetRequiredService<CapturedExceptions>().Last}";
    }

    /// <summary>Creates a product through <c>CreateProductCommand</c> (the signed-in user needs <c>products.manage</c>).</summary>
    public Task<Guid> CreateProductAsync(
        string name,
        string? sku = null,
        decimal price = 5m,
        decimal? minStock = null,
        Guid? categoryId = null,
        Domain.Catalog.SaleUnit saleUnit = Domain.Catalog.SaleUnit.Each,
        params string[] barcodes)
        => SendOkAsync(new YourPOS.Application.Catalog.CreateProductCommand(name, sku, categoryId, saleUnit, price, 0m, minStock, barcodes));

    /// <summary>Posts stock through <c>AdjustStockCommand</c> (the signed-in user needs <c>inventory.adjust</c>).</summary>
    public Task<YourPOS.Application.Inventory.StockAdjustmentResult> AdjustAsync(
        Guid productId, YourPOS.Application.Inventory.StockAdjustmentKind kind, decimal quantity, decimal? unitCost = null, string? reason = "test")
        => SendOkAsync(new YourPOS.Application.Inventory.AdjustStockCommand(
            productId, kind, quantity, unitCost, kind == YourPOS.Application.Inventory.StockAdjustmentKind.InitialStock ? null : reason));

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    public static Guid RoleIdOf(SystemRole role) => role switch
    {
        SystemRole.Owner => SystemRoles.OwnerId,
        SystemRole.Manager => SystemRoles.ManagerId,
        SystemRole.Cashier => SystemRoles.CashierId,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };
}

public static class ApplicationHostExtensions
{
    /// <summary>Builds the real application container (see <see cref="ApplicationHost"/>) pointed at <paramref name="db"/>.</summary>
    public static ApplicationHost CreateApplicationHost(this TestDatabase db, FakeClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        clock ??= new FakeClock();
        var (host, port) = db.Fixture.Endpoint;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Host"] = host,
            ["Database:Port"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Database"] = db.Name,
            ["Database:Username"] = PostgresFixture.AppRole,
            ["Database:MaxPoolSize"] = "8",
        }).Build();

        var services = new ServiceCollection();
        var captured = new CapturedExceptions();
        services.AddLogging(logging => logging.AddProvider(captured));
        services.AddSingleton(captured);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton<IDatabaseCredentialProvider>(new FixedCredentialProvider(db.Fixture.PasswordOf(PostgresFixture.AppRole)));
        services.AddInfrastructure(configuration, new DevelopmentHostEnvironment());
        services.AddApplication();
        services.AddSingleton<YourPOS.Application.Abstractions.Identity.IPasswordHasher>(new YourPOS.Infrastructure.Security.Pbkdf2PasswordHasher(1_000));

        return new ApplicationHost(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }), clock);
    }

    private sealed class FixedCredentialProvider(string password) : IDatabaseCredentialProvider
    {
        public string GetPassword(DatabaseCredentialKind kind) => password;
    }

    private sealed class DevelopmentHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "YourPOS.IntegrationTests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

/// <summary>A logger provider that keeps the last exception logged by the pipeline (Unexpected failures carry no detail).</summary>
public sealed class CapturedExceptions : ILoggerProvider, ILogger
{
    private Exception? _last;

    public Exception? Last => Volatile.Read(ref _last);

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (exception is not null)
        {
            Volatile.Write(ref _last, exception);
        }
    }

    public void Dispose()
    {
    }
}
