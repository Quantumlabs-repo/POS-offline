using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Authorization;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// The application shell (DESIGN-SYSTEM §8, ARCHITECTURE §11.1): composes the rail, top bar, Register header, license
/// banner, status bar and the page <see cref="Content"/> bound to the current navigation ViewModel. Two modes in one
/// window: back office (rail + top bar) and Register (compact header, no rail), taken from the current destination.
/// Language switching, Ctrl+B / Ctrl+R / Ctrl+1..9 / F1 are commands here; the shell NEVER recreates pages on a language
/// switch.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly INavigationService _navigation;
    private readonly UserSessionContext _session;
    private readonly IDialogService _dialogs;
    private readonly IShortcutCatalog _shortcuts;
    private readonly LanguageSwitcher _languages;
    private readonly IUiThread _ui;
    private readonly ILogger<ShellViewModel> _logger;
    private readonly ISessionCoordinator? _sessions;
    private NavigationDestination? _lastBackOffice;

    public ShellViewModel(
        INavigationService navigation,
        UserSessionContext session,
        NavigationRailViewModel rail,
        TopBarViewModel topBar,
        RegisterHeaderViewModel registerHeader,
        LicenseBannerViewModel licenseBanner,
        StatusBarViewModel statusBar,
        DialogHostViewModel dialogHost,
        IDialogService dialogs,
        IShortcutCatalog shortcuts,
        LanguageSwitcher languages,
        IUiThread ui,
        ILogger<ShellViewModel> logger,
        ISessionCoordinator? sessions = null)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(rail);
        ArgumentNullException.ThrowIfNull(topBar);
        ArgumentNullException.ThrowIfNull(registerHeader);
        ArgumentNullException.ThrowIfNull(licenseBanner);
        ArgumentNullException.ThrowIfNull(statusBar);
        ArgumentNullException.ThrowIfNull(dialogHost);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(shortcuts);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(logger);
        _navigation = navigation;
        _session = session;
        Rail = rail;
        TopBar = topBar;
        RegisterHeader = registerHeader;
        LicenseBanner = licenseBanner;
        StatusBar = statusBar;
        DialogHost = dialogHost;
        _dialogs = dialogs;
        _shortcuts = shortcuts;
        _languages = languages;
        _ui = ui;
        _logger = logger;
        _sessions = sessions;

        _navigation.Navigated += OnNavigated;
        _session.SessionChanged += OnSessionChanged;
        SyncFromNavigation();
    }

    public NavigationRailViewModel Rail { get; }

    public TopBarViewModel TopBar { get; }

    public RegisterHeaderViewModel RegisterHeader { get; }

    public LicenseBannerViewModel LicenseBanner { get; }

    public StatusBarViewModel StatusBar { get; }

    public DialogHostViewModel DialogHost { get; }

    /// <summary>The current page ViewModel, or a <see cref="NoAccessViewModel"/> when the account can open nothing.</summary>
    [ObservableProperty]
    private object? _content;

    /// <summary>
    /// True once startup completed and the shell is the window content. The window-level shortcuts (F1, Ctrl+B, Ctrl+R,
    /// Ctrl+1..9) are bound while the startup screens (and, in Phase 4, the login) are showing, so every shortcut command is
    /// disabled until <see cref="EnterAsync"/> ran.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SwitchToRegisterCommand), nameof(SwitchToBackOfficeCommand), nameof(ShowShortcutsCommand), nameof(ActivateRailItemCommand), nameof(LockCommand))]
    private bool _isActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRegisterMode), nameof(ShowRail))]
    private ShellMode _mode = ShellMode.BackOffice;

    public bool IsRegisterMode => Mode == ShellMode.Register;

    /// <summary>The rail is shown in back office only.</summary>
    public bool ShowRail => Mode == ShellMode.BackOffice;

    /// <summary>
    /// Opens the landing page after startup (DESIGN-SYSTEM §8.1): a permitted Register destination when the session has
    /// <c>sales.create</c>, else the dashboard when registered and permitted, else the first permitted rail item, else the
    /// no-access state.
    /// </summary>
    public async Task EnterAsync(CancellationToken ct = default)
    {
        IsActive = true;
        Rail.Refresh();
        var landing = ChooseLanding();
        if (landing is null)
        {
            await _navigation.ResetAsync(force: true, ct);
            Content = new NoAccessViewModel();
            Mode = ShellMode.BackOffice;
            return;
        }

        await _navigation.NavigateToAsync(landing, null, ct);
    }

    /// <summary>The first back-office page (rail order) or Register page the session may open, for the landing rules.</summary>
    internal NavigationDestination? ChooseLanding()
    {
        var permitted = _navigation.Destinations
            .Where(destination => (NavigationRailViewModel.IncludesDebugDestinations || !destination.IsDebugOnly) && _navigation.IsPermitted(destination))
            .OrderBy(destination => destination.Group)
            .ThenBy(destination => destination.Order)
            .ToList();

        if (_session.Has(PermissionCodes.SalesCreate) && permitted.FirstOrDefault(destination => destination.Mode == ShellMode.Register) is { } register)
        {
            return register;
        }

        return permitted.FirstOrDefault(destination => destination.Id == WellKnownDestinations.Dashboard)
               ?? permitted.FirstOrDefault(destination => destination.Mode == ShellMode.BackOffice && !destination.IsDebugOnly)
               ?? permitted.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanSwitchToRegister))]
    private async Task SwitchToRegisterAsync()
    {
        if (RegisterDestination() is { } register)
        {
            await NavigateLoggedAsync(register);
        }
    }

    private bool CanSwitchToRegister() => IsActive && Mode == ShellMode.BackOffice && RegisterDestination() is not null;

    [RelayCommand(CanExecute = nameof(CanSwitchToBackOffice))]
    private async Task SwitchToBackOfficeAsync()
    {
        var target = _lastBackOffice is { } last && _navigation.IsPermitted(last) ? last : FirstBackOffice();
        if (target is not null)
        {
            await NavigateLoggedAsync(target);
        }
    }

    private bool CanSwitchToBackOffice() => IsActive && Mode == ShellMode.Register && FirstBackOffice() is not null;

    /// <summary>Opens the F1 shortcut sheet listing what works on this PC.</summary>
    [RelayCommand(CanExecute = nameof(IsActive))]
    private async Task ShowShortcutsAsync()
    {
        if (_dialogs.IsDialogOpen)
        {
            return;
        }

        await _dialogs.ShowAsync(new ShortcutSheetViewModel(_shortcuts.Current));
    }

    /// <summary>Ctrl+1..9: activates visible rail item <paramref name="index"/> (0-based). Back office only.</summary>
    [RelayCommand(CanExecute = nameof(IsActive))]
    private async Task ActivateRailItemAsync(int index)
    {
        if (Mode != ShellMode.BackOffice || _dialogs.IsDialogOpen)
        {
            return;
        }

        try
        {
            await Rail.ActivateByIndexAsync(index);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Rail activation {Index} failed.", index);
        }
    }

    /// <summary>Ctrl+L: locks the session (the lock screen replaces the window content until the user unlocks).</summary>
    [RelayCommand(CanExecute = nameof(CanLock))]
    private Task LockAsync() => _sessions!.LockAsync();

    private bool CanLock() => IsActive && _sessions is not null && _session.IsAuthenticated;

    /// <summary>Language switch from the user menu (refused while a dialog is open).</summary>
    [RelayCommand]
    private Task SetLanguageAsync(string language) => _languages.SwitchAsync(language);

    public void Dispose()
    {
        _navigation.Navigated -= OnNavigated;
        _session.SessionChanged -= OnSessionChanged;
        Rail.Dispose();
        TopBar.Dispose();
        RegisterHeader.Dispose();
        LicenseBanner.Dispose();
        StatusBar.Dispose();
    }

    private NavigationDestination? RegisterDestination()
        => _navigation.Destinations.FirstOrDefault(destination => destination.Mode == ShellMode.Register && _navigation.IsPermitted(destination));

    private NavigationDestination? FirstBackOffice()
        => _navigation.Destinations
            .Where(destination => destination.Mode == ShellMode.BackOffice
                                  && (NavigationRailViewModel.IncludesDebugDestinations || !destination.IsDebugOnly)
                                  && _navigation.IsPermitted(destination))
            .OrderBy(destination => destination.Group)
            .ThenBy(destination => destination.Order)
            .FirstOrDefault();

    private async Task NavigateLoggedAsync(NavigationDestination destination)
    {
        try
        {
            await _navigation.NavigateToAsync(destination);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Navigation to {Destination} failed.", destination.Id);
        }
    }

    private void OnNavigated(object? sender, EventArgs e) => _ui.Post(SyncFromNavigation);

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        RegisterHeader.CanGoToBackOffice = FirstBackOffice() is not null;
        SwitchToRegisterCommand.NotifyCanExecuteChanged();
        SwitchToBackOfficeCommand.NotifyCanExecuteChanged();
        LockCommand.NotifyCanExecuteChanged();
    });

    private void SyncFromNavigation()
    {
        var destination = _navigation.CurrentDestination;
        if (_navigation.Current is not null)
        {
            Content = _navigation.Current;
        }
        else if (Content is not NoAccessViewModel)
        {
            Content = null;
        }

        Mode = destination?.Mode ?? ShellMode.BackOffice;
        if (destination is { Mode: ShellMode.BackOffice })
        {
            _lastBackOffice = destination;
        }

        RegisterHeader.CanGoToBackOffice = FirstBackOffice() is not null;
        SwitchToRegisterCommand.NotifyCanExecuteChanged();
        SwitchToBackOfficeCommand.NotifyCanExecuteChanged();
    }
}
