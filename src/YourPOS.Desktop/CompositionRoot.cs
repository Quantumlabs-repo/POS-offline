using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using YourPOS.Application;
using YourPOS.Desktop.ErrorHandling;
using YourPOS.Desktop.Localization;
using YourPOS.Desktop.Shell;
using YourPOS.Infrastructure;

namespace YourPOS.Desktop;

/// <summary>
/// The composition root (ARCHITECTURE §2.2, §11.1). This file and <c>App.xaml.cs</c> are the only Desktop code allowed
/// to use <c>YourPOS.Infrastructure</c>, and only to register it. Everything else in Desktop talks to Application
/// abstractions (IDispatcher) and Desktop services.
/// </summary>
internal static class CompositionRoot
{
    /// <summary>
    /// Builds the generic host. Defaults are disabled: configuration sources and logging are owned by
    /// <c>AddYourPosConfiguration</c> / <c>AddYourPosLogging</c> (ARCHITECTURE §12, §14), so no stray environment-variable
    /// or command-line configuration and no default console/EventLog providers exist on customer machines.
    /// The environment is Production unless a developer launch profile sets <c>DOTNET_ENVIRONMENT</c> in a Debug build.
    /// </summary>
    public static IHost BuildHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            DisableDefaults = true,
            ApplicationName = "YourPOS",
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = ResolveEnvironmentName(),
        });

        builder.AddYourPosConfiguration();
        builder.AddYourPosLogging();
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
        builder.Services.AddDesktop();

        return builder.Build();
    }

    /// <summary>
    /// Release builds are always Production: a <c>DOTNET_ENVIRONMENT</c> variable on a customer PC must never select the
    /// Development license stub, the environment-variable database credentials or <c>Paths:DataRoot</c>
    /// (ARCHITECTURE §9.3, §12; SECURITY.md §10). Only Debug builds honour the developer launch profile.
    /// </summary>
    private static string ResolveEnvironmentName()
    {
#if DEBUG
        var environmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        return string.IsNullOrWhiteSpace(environmentName) ? Environments.Production : environmentName.Trim();
#else
        return Environments.Production;
#endif
    }

    /// <summary>Desktop services: localization, error presentation, global handlers, shell.</summary>
    public static IServiceCollection AddDesktop(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<LocalizationService>();
        services.AddSingleton<ILocalizationService>(sp => sp.GetRequiredService<LocalizationService>());

        services.AddSingleton<ErrorNoticePresenter>();
        services.AddSingleton<GlobalExceptionHandler>();

        services.AddTransient<ShellViewModel>();
        services.AddTransient<MainWindow>();

        return services;
    }
}
