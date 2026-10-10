using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation;

public static class PresentationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the WPF-free presentation services and shell ViewModels (Phase 3). The composition root must also
    /// register what only the desktop can provide: <c>IUiThread</c>, <c>IAppLifetime</c>, <c>IStringTable</c>,
    /// <c>ILocalizationService</c> and optionally <c>IInputLanguageMonitor</c> (see p3-contracts-shell.md). Hook defaults
    /// (shift, backup, language preference, input language) are registered with <c>TryAdd</c>, so a later phase or
    /// Desktop registers its own BEFORE or AFTER this call and wins. Page destinations are added by their own phases with
    /// <see cref="NavigationServiceCollectionExtensions.AddNavigationDestination{TViewModel}"/>.
    /// </summary>
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);

        // Formatting source: one instance serves IDisplaySettings and the startup loader.
        services.TryAddSingleton<DisplaySettingsService>();
        services.TryAddSingleton<IDisplaySettings>(sp => sp.GetRequiredService<DisplaySettingsService>());

        // Status, errors, dialogs, navigation.
        services.TryAddSingleton<StatusMessageService>();
        services.TryAddSingleton<IStatusMessageService>(sp => sp.GetRequiredService<StatusMessageService>());
        services.TryAddSingleton<DatabaseStatusMonitor>();
        services.TryAddSingleton<IDatabaseStatus>(sp => sp.GetRequiredService<DatabaseStatusMonitor>());
        services.TryAddSingleton<DialogHostViewModel>();
        services.TryAddSingleton<IDialogService, DialogService>();
        services.TryAddSingleton<IErrorPresenter, ErrorPresenter>();
        services.TryAddSingleton<INavigationService, NavigationService>();

        // Shortcut catalog: the global entries now, Phase 7 adds the Register keys.
        foreach (var entry in ShortcutCatalog.GlobalEntries)
        {
            services.AddSingleton(entry);
        }

        services.TryAddSingleton<IShortcutCatalog, ShortcutCatalog>();

        // Inert hook defaults (later phases replace them).
        services.TryAddSingleton<IShiftStatusProvider, NoShiftStatusProvider>();
        services.TryAddSingleton<IBackupStatusProvider, NoBackupStatusProvider>();
        services.TryAddSingleton<ILanguagePreferenceStore, NoLanguagePreferenceStore>();
        services.TryAddSingleton<IInputLanguageMonitor, NoInputLanguageMonitor>();

        // Shell ViewModels: one window, one shell, so singletons.
        services.TryAddSingleton<LanguageSwitcher>();
        services.TryAddSingleton<NavigationRailViewModel>();
        services.TryAddSingleton<TopBarViewModel>();
        services.TryAddSingleton<RegisterHeaderViewModel>();
        services.TryAddSingleton<LicenseBannerViewModel>();
        services.TryAddSingleton<StatusBarViewModel>();
        services.TryAddSingleton<ShellViewModel>();
        services.TryAddSingleton<StartupViewModel>();
        services.TryAddSingleton<MainWindowViewModel>();

        return services;
    }
}
