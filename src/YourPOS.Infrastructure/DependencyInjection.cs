using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Serilog;
using YourPOS.Application;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Errors;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Errors;
using YourPOS.Infrastructure.Hardware;
using YourPOS.Infrastructure.Licensing;
using YourPOS.Infrastructure.Logging;
using YourPOS.Infrastructure.Persistence;
using YourPOS.Infrastructure.Persistence.Audit;
using YourPOS.Infrastructure.Persistence.Credentials;
using YourPOS.Infrastructure.Persistence.Health;
using YourPOS.Infrastructure.Persistence.Identity;
using YourPOS.Infrastructure.Persistence.Queries;
using YourPOS.Infrastructure.Persistence.Repositories;
using YourPOS.Infrastructure.Persistence.Settings;
using YourPOS.Infrastructure.Security;
using YourPOS.Infrastructure.Settings;
using YourPOS.Infrastructure.Time;

namespace YourPOS.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Layers the configuration sources (ARCHITECTURE §12): shipped appsettings.json, ProgramData connection.json and
    /// appsettings.machine.json, and Development-only overrides. Replaces every default host configuration source
    /// (environment variables, command line, content-root files); see <see cref="YourPosConfigurationSources"/>.
    /// </summary>
    public static IHostApplicationBuilder AddYourPosConfiguration(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var machineFileStatus = new MachineSettingsFileStatus();
        var paths = YourPosConfigurationSources.Apply(builder.Configuration, builder.Environment, AppContext.BaseDirectory, machineFileStatus);
        builder.Services.TryAddSingleton(paths);
        builder.Services.TryAddSingleton(machineFileStatus);
        return builder;
    }

    /// <summary>
    /// Configures Serilog with enrichers and redaction (ARCHITECTURE §14). Serilog replaces the default providers; the
    /// logger is flushed and disposed when the host's service provider is disposed.
    /// </summary>
    public static IHostApplicationBuilder AddYourPosLogging(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var environment = builder.Environment;
        var paths = YourPosPaths.Resolve(environment, builder.Configuration);

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog((services, configuration) => YourPosLogging.Configure(configuration, services, environment, paths));
        return builder;
    }

    /// <summary>Registers infrastructure adapters for Application ports and typed options (critical ones with ValidateOnStart).</summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var isDevelopment = environment.IsDevelopment();
        services.TryAddSingleton(YourPosPaths.Resolve(environment, configuration));

        AddOptions(services, configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock, SystemClock>();

        // Optional capability configuration (U15): read by the profile itself, never through validated options.
        services.TryAddSingleton<MachineSettingsFileStatus>();
        var hardwareSection = configuration.GetSection(HardwareOptions.SectionName);
        services.TryAddSingleton(sp => new HardwareProfile(
            hardwareSection, sp.GetRequiredService<MachineSettingsFileStatus>(), sp.GetRequiredService<ILogger<HardwareProfile>>()));
        services.TryAddSingleton<IHardwareProfile>(sp => sp.GetRequiredService<HardwareProfile>());

        AddLicensing(services, isDevelopment);
        AddErrorTranslation(services);
        AddDatabaseAccess(services, isDevelopment);
        AddPersistence(services);

        // Query handlers whose data source is Infrastructure (display settings): the dispatcher resolves them by contract.
        services.AddApplicationHandlersFrom(typeof(DependencyInjection).Assembly);

        return services;
    }

    /// <summary>
    /// Critical configuration (U15) is validated on start: an invalid value stops the app with the configuration error
    /// screen (exit code 2). Optional capability configuration never is: <c>Hardware</c> is read by
    /// <see cref="HardwareProfile"/> (per-device states), and <c>Scanner</c> tuning is validated on use only.
    /// </summary>
    private static void AddOptions(IServiceCollection services, IConfiguration configuration)
    {
        AddValidatedOptions<DatabaseOptions, DatabaseOptionsValidator>(services, configuration, DatabaseOptions.SectionName, validateOnStart: true);
        AddValidatedOptions<BackupOptions, BackupOptionsValidator>(services, configuration, BackupOptions.SectionName, validateOnStart: true);
        AddValidatedOptions<LoggingOptions, LoggingOptionsValidator>(services, configuration, LoggingOptions.SectionName, validateOnStart: true);
        AddValidatedOptions<LicenseOptions, LicenseOptionsValidator>(services, configuration, LicenseOptions.SectionName, validateOnStart: true);

        // Optional capability: the Phase 7 scanner listener must fall back to the defaults (with a warning) instead of
        // reading IOptions<ScannerOptions>.Value, which throws for an invalid value.
        AddValidatedOptions<ScannerOptions, ScannerOptionsValidator>(services, configuration, ScannerOptions.SectionName, validateOnStart: false);
    }

    private static void AddValidatedOptions<TOptions, TValidator>(
        IServiceCollection services, IConfiguration configuration, string section, bool validateOnStart)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        // Equivalent to .Bind(section), except that binder type errors surface as OptionsValidationException.
        var configurationSection = configuration.GetSection(section);
        var builder = services.AddOptions<TOptions>()
            .Configure(options => OptionsSectionBinder.Bind(configurationSection, options, section));
        if (validateOnStart)
        {
            builder.ValidateOnStart();
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOptionsChangeTokenSource<TOptions>>(
            new ConfigurationChangeTokenSource<TOptions>(configurationSection)));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TOptions>, TValidator>());
    }

    private static void AddLicensing(IServiceCollection services, bool isDevelopment)
    {
        if (isDevelopment)
        {
            // Dev stub, Development ONLY (ARCHITECTURE §9.3). Phase 15 registers LicenseStateAdapter instead.
            services.TryAddSingleton<ILicenseState, DevelopmentLicenseState>();
            return;
        }

        // No real adapter until Phase 15: refuse to start rather than run unlicensed or with the dev stub.
        services.TryAddSingleton<MissingLicenseAdapterGuard>();
        services.TryAddSingleton<ILicenseState>(sp => sp.GetRequiredService<MissingLicenseAdapterGuard>());
        services.AddSingleton<IValidateOptions<LicenseOptions>>(sp => sp.GetRequiredService<MissingLicenseAdapterGuard>());
    }

    private static void AddErrorTranslation(IServiceCollection services)
    {
        services.TryAddSingleton(UniqueConstraintErrorMap.CreateDefault());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionTranslator, NpgsqlExceptionTranslator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionTranslator, ConfigurationExceptionTranslator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionTranslator, DeviceExceptionTranslator>());
    }

    private static void AddDatabaseAccess(IServiceCollection services, bool isDevelopment)
    {
        if (isDevelopment)
        {
            // YOURPOS_DB_PASSWORD; never JSON (SECURITY.md §10).
            services.TryAddSingleton<IDatabaseCredentialProvider, EnvironmentCredentialProvider>();
        }
        else
        {
            services.TryAddSingleton<ISecretProtector>(_ => OperatingSystem.IsWindows()
                ? new DpapiSecretProtector()
                : new UnsupportedPlatformSecretProtector());
            services.TryAddSingleton<IDatabaseCredentialProvider, ProtectedFileCredentialProvider>();
        }

        services.TryAddSingleton<NpgsqlConnectionStringFactory>();
    }

    /// <summary>
    /// EF Core persistence (ARCHITECTURE §5, Phase 2): one Npgsql data source (app role, password supplied per physical
    /// connection), a singleton context factory and one scoped <see cref="PosDbContext"/> per dispatch scope, shared by
    /// the unit of work, repositories, allocator, draft store and audit trail. No retrying execution strategy.
    /// </summary>
    private static void AddPersistence(IServiceCollection services)
    {
        services.TryAddSingleton(sp => sp.GetRequiredService<NpgsqlConnectionStringFactory>()
            .CreateDataSource(sp.GetService<ILoggerFactory>()));
        services.AddDbContextFactory<PosDbContext>(
            (sp, options) => PosDbContextOptions.Configure(options, sp.GetRequiredService<NpgsqlDataSource>()),
            ServiceLifetime.Singleton);
        services.TryAddScoped(sp => sp.GetRequiredService<IDbContextFactory<PosDbContext>>().CreateDbContext());

        services.TryAddScoped<StagedCheckoutDraftDeletion>();
        services.TryAddScoped<IUnitOfWork, UnitOfWork>();
        services.TryAddScoped<AuditRecordFactory>();
        services.TryAddScoped<IAuditTrail, AuditTrail>();
        services.TryAddScoped<IIndependentAuditWriter, IndependentAuditWriter>();

        services.TryAddScoped<IProductRepository, ProductRepository>();
        services.TryAddScoped<IInventoryRepository, InventoryRepository>();
        services.TryAddScoped<ICategoryRepository, CategoryRepository>();
        services.TryAddScoped<ICatalogQueries, CatalogQueries>();
        services.TryAddScoped<IInventoryQueries, InventoryQueries>();
        services.TryAddScoped<IStoreSettings, StoreSettingsReader>();
        services.TryAddScoped<ICashSessionRepository, CashSessionRepository>();
        services.TryAddScoped<ISaleRepository, SaleRepository>();
        services.TryAddScoped<IDocumentNumberAllocator, DocumentNumberAllocator>();
        services.TryAddScoped<ICheckoutDraftStore, CheckoutDraftStore>();
        services.TryAddScoped<IDatabaseHealthCheck, DatabaseHealthCheck>();
        services.TryAddScoped<IDatabaseIntegrityCheck, DatabaseIntegrityCheck>();

        // Identity (Phase 4): repositories, queries, setup lock and settings store share the scoped context; the
        // counter writer uses its own context and transaction (R4); the hasher is a stateless singleton.
        services.TryAddScoped<IUserRepository, UserRepository>();
        services.TryAddScoped<IRoleRepository, RoleRepository>();
        services.TryAddScoped<IOwnerRecoveryStore, OwnerRecoveryStore>();
        services.TryAddScoped<IFirstRunSetupLock, FirstRunSetupLock>();
        services.TryAddScoped<IIdentityQueries, IdentityQueries>();
        services.TryAddScoped<IBusinessSettingsStore, BusinessSettingsStore>();
        services.TryAddScoped<ISecurityCounterWriter, SecurityCounterWriter>();
        services.TryAddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
    }
}
