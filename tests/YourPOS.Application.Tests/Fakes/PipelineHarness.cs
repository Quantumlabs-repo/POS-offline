using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes.Identity;

namespace YourPOS.Application.Tests.Fakes;

/// <summary>A real Application container (AddApplication + test-assembly handlers) over recording fakes.</summary>
public sealed class PipelineHarness : IAsyncDisposable
{
    private PipelineHarness(ServiceProvider services, StepRecorder steps, RecordingLoggerProvider logs)
    {
        Services = services;
        Steps = steps;
        Logs = logs;
    }

    public ServiceProvider Services { get; }

    public StepRecorder Steps { get; }

    public RecordingLoggerProvider Logs { get; }

    public IDispatcher Dispatcher => Services.GetRequiredService<IDispatcher>();

    public UserSessionContext Session => Services.GetRequiredService<UserSessionContext>();

    public FakeClock Clock => Services.GetRequiredService<FakeClock>();

    public FakeLicenseState License => Services.GetRequiredService<FakeLicenseState>();

    public FakeUnitOfWork UnitOfWork => Services.GetRequiredService<FakeUnitOfWork>();

    public FakeIndependentAuditWriter Audit => Services.GetRequiredService<FakeIndependentAuditWriter>();

    public FakeSecurityCounterWriter Counters => Services.GetRequiredService<FakeSecurityCounterWriter>();

    public FakeIdentityStore Identity => Services.GetRequiredService<FakeIdentityStore>();

    public FakePasswordHasher Hasher => Services.GetRequiredService<FakePasswordHasher>();

    public RecordingAuditTrail AuditTrail => Services.GetRequiredService<RecordingAuditTrail>();

    public FakeFirstRunSetupLock SetupLock => Services.GetRequiredService<FakeFirstRunSetupLock>();

    public FakeBusinessSettingsStore Settings => Services.GetRequiredService<FakeBusinessSettingsStore>();

    public IOverrideGrantStore Grants => Services.GetRequiredService<IOverrideGrantStore>();

    public FakeProductRepository Products => Services.GetRequiredService<FakeProductRepository>();

    public FakeCategoryRepository Categories => Services.GetRequiredService<FakeCategoryRepository>();

    public FakeInventoryRepository Inventory => Services.GetRequiredService<FakeInventoryRepository>();

    public CatalogCallLog CatalogCalls => Services.GetRequiredService<CatalogCallLog>();

    public static PipelineHarness Create(Action<IServiceCollection>? configure = null)
    {
        var steps = new StepRecorder();
        var logs = new RecordingLoggerProvider(steps);
        var services = new ServiceCollection();

        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.AddSingleton(steps);
        services.AddSingleton<CorrelationSightings>();
        services.AddSingleton<FakeClock>();
        services.AddSingleton<IClock>(sp => sp.GetRequiredService<FakeClock>());
        services.AddSingleton<FakeLicenseState>();
        services.AddSingleton<ILicenseState>(sp => sp.GetRequiredService<FakeLicenseState>());
        services.AddSingleton<FakeUnitOfWork>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<FakeUnitOfWork>());
        services.AddSingleton<FakeIndependentAuditWriter>();
        services.AddSingleton<IIndependentAuditWriter>(sp => sp.GetRequiredService<FakeIndependentAuditWriter>());
        services.AddSingleton<FakeSecurityCounterWriter>();
        services.AddSingleton<ISecurityCounterWriter>(sp => sp.GetRequiredService<FakeSecurityCounterWriter>());

        // Application handlers that front an Infrastructure port (startup database check) need the port to build.
        services.AddSingleton<IDatabaseHealthCheck, UnavailableDatabaseHealthCheck>();

        // Identity ports (Phase 4): the real Application handlers are registered by AddApplication.
        services.AddSingleton<FakeIdentityStore>();
        services.AddSingleton<IUserRepository>(sp => sp.GetRequiredService<FakeIdentityStore>());
        services.AddSingleton<IRoleRepository>(sp => sp.GetRequiredService<FakeIdentityStore>());
        services.AddSingleton<IOwnerRecoveryStore>(sp => sp.GetRequiredService<FakeIdentityStore>());
        services.AddSingleton<IIdentityQueries>(sp => sp.GetRequiredService<FakeIdentityStore>());
        services.AddSingleton<FakePasswordHasher>();
        services.AddSingleton<IPasswordHasher>(sp => sp.GetRequiredService<FakePasswordHasher>());
        services.AddSingleton<RecordingAuditTrail>();
        services.AddSingleton<FakeFirstRunSetupLock>();
        services.AddSingleton<IFirstRunSetupLock>(sp => sp.GetRequiredService<FakeFirstRunSetupLock>());
        services.AddSingleton<FakeBusinessSettingsStore>();
        services.AddSingleton<IBusinessSettingsStore>(sp => sp.GetRequiredService<FakeBusinessSettingsStore>());

        services.AddCatalogFakes();
        services.AddApplication();
        services.AddApplicationHandlersFrom(typeof(PipelineHarness).Assembly);
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        return new PipelineHarness(provider, steps, logs);
    }

    /// <summary>Signs in a test user holding exactly <paramref name="permissions"/>.</summary>
    public Guid SignIn(params string[] permissions)
    {
        var userId = Guid.CreateVersion7();
        Session.BeginSession(userId, Guid.CreateVersion7(), "tester", permissions);
        return userId;
    }

    public ValueTask DisposeAsync() => Services.DisposeAsync();
}

/// <summary>Stand-in for the Infrastructure database check so every Application handler can be constructed.</summary>
internal sealed class UnavailableDatabaseHealthCheck : IDatabaseHealthCheck
{
    public Task<DatabaseHealthReport> CheckAsync(CancellationToken ct)
        => Task.FromResult(new DatabaseHealthReport(DatabaseHealthStatus.Unavailable, [], [], []));
}
