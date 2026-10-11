using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using YourPOS.Application;
using YourPOS.Desktop.ErrorHandling;
using YourPOS.Desktop.Localization;
using YourPOS.Desktop.Services;
using YourPOS.Desktop.Shell;
using YourPOS.Infrastructure;
using YourPOS.Presentation;
using YourPOS.Presentation.Gallery;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Threading;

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

    /// <summary>
    /// Debug builds accept the pseudo-locales <c>qps-ploc</c>/<c>qps-plocm</c> for layout review (DESIGN-SYSTEM §13.12);
    /// Release builds never do.
    /// </summary>
#if DEBUG
    internal const bool AllowPseudoLocales = true;
#else
    internal const bool AllowPseudoLocales = false;
#endif

    /// <summary>
    /// Desktop services: localization (Presentation service over the Desktop resx adapter), the WPF implementations of the
    /// Presentation hooks (UI thread, app lifetime, Windows input language), the Presentation shell (navigation, dialogs,
    /// status, startup, shell ViewModels) and the global error handlers. Page destinations are registered by their own
    /// phases through <c>AddNavigationDestination</c> (only the Debug component gallery exists in Phase 3).
    /// </summary>
    public static IServiceCollection AddDesktop(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IStringTable, ResxStringTable>();
        services.AddSingleton(sp => new LocalizationService(
            sp.GetRequiredService<IStringTable>(),
            sp.GetRequiredService<ILogger<LocalizationService>>(),
            allowPseudoLocales: AllowPseudoLocales));
        services.AddSingleton<ILocalizationService>(sp => sp.GetRequiredService<LocalizationService>());

        services.AddSingleton<ErrorNoticePresenter>();
        services.AddSingleton<GlobalExceptionHandler>();

        // The Presentation shell, then what only the desktop can provide (p3-contracts-shell.md).
        services.AddPresentation();
        services.AddIdentityPresentation();
        services.AddCatalogPresentation();
        services.Replace(ServiceDescriptor.Singleton<IUserActivityMonitor, WpfUserActivityMonitor>());
        services.AddSingleton<IUiThread, WpfUiThread>();
        services.AddSingleton<IAppLifetime, WpfAppLifetime>();
        services.Replace(ServiceDescriptor.Singleton<IInputLanguageMonitor, WindowsInputLanguageMonitor>());

#if DEBUG
        // The component gallery is the Windows visual-review artefact: Debug builds only, no permission needed.
        services.AddNavigationDestination<ComponentGalleryViewModel>(
            WellKnownDestinations.ComponentGallery, "Gallery.Title", "Box", requiredPermission: null, NavigationGroup.Administration, order: 900, isDebugOnly: true);
#endif

        services.AddTransient<MainWindow>();

        return services;
    }
}
