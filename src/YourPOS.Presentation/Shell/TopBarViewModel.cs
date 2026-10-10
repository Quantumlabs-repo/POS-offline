using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// The back-office top bar (DESIGN-SYSTEM §8.2, 48 DIP): store name, breadcrumb (destination label plus an optional page
/// detail), shift indicator, license chip (only when not Full), and the user menu (signed-in name, Language submenu).
/// Lock / Sign out / Change password are Phase 4 additions to the same menu.
/// </summary>
public sealed partial class TopBarViewModel : ObservableObject, IDisposable
{
    private readonly IDisplaySettings _display;
    private readonly INavigationService _navigation;
    private readonly ILicenseState _license;
    private readonly IShiftStatusProvider _shift;
    private readonly UserSessionContext _session;
    private readonly ILocalizationService _localization;
    private readonly LanguageSwitcher _languages;
    private readonly DialogHostViewModel _dialogs;
    private readonly IUiThread _ui;
    private readonly TimeProvider _time;
    private readonly ISessionCoordinator? _sessions;

    public TopBarViewModel(
        IDisplaySettings display,
        INavigationService navigation,
        ILicenseState license,
        IShiftStatusProvider shift,
        UserSessionContext session,
        ILocalizationService localization,
        LanguageSwitcher languages,
        DialogHostViewModel dialogs,
        IUiThread ui,
        TimeProvider time,
        ISessionCoordinator? sessions = null)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(license);
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _display = display;
        _navigation = navigation;
        _license = license;
        _shift = shift;
        _session = session;
        _localization = localization;
        _languages = languages;
        _dialogs = dialogs;
        _ui = ui;
        _time = time;
        _sessions = sessions;

        _display.PropertyChanged += OnDisplayChanged;
        _navigation.Navigated += OnNavigated;
        _license.Changed += OnLicenseChanged;
        _shift.Changed += OnShiftChanged;
        _session.SessionChanged += OnSessionChanged;
        _localization.LanguageChanged += OnLanguageChanged;
        _dialogs.PropertyChanged += OnDialogsChanged;
        Refresh();
    }

    /// <summary>The store name (user data, any script); empty until the display settings load.</summary>
    [ObservableProperty]
    private string _storeName = string.Empty;

    /// <summary>The destination label of the current page (breadcrumb root), or null on no page.</summary>
    [ObservableProperty]
    private LocalizedText? _breadcrumb;

    /// <summary>A page-specific tail ("Coca-Cola 330 ml") after the breadcrumb root; user data.</summary>
    [ObservableProperty]
    private string? _breadcrumbDetail;

    [ObservableProperty]
    private LocalizedText? _shiftText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLicenseChip))]
    private LocalizedText? _licenseChipText;

    [ObservableProperty]
    private BadgeTone _licenseChipTone;

    /// <summary>The signed-in username (user data), or null when nobody is signed in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn))]
    [NotifyCanExecuteChangedFor(nameof(LockCommand), nameof(SignOutCommand), nameof(ChangePasswordCommand))]
    private string? _userName;

    [ObservableProperty]
    private bool _isLanguageSwitchEnabled = true;

    public bool HasLicenseChip => LicenseChipText is not null;

    public bool IsSignedIn => UserName is not null;

    /// <summary>The Language submenu entries (current marked); rebuilt when the language changes.</summary>
    public ObservableCollection<LanguageOption> Languages { get; } = [];

    public void Dispose()
    {
        _display.PropertyChanged -= OnDisplayChanged;
        _navigation.Navigated -= OnNavigated;
        _license.Changed -= OnLicenseChanged;
        _shift.Changed -= OnShiftChanged;
        _session.SessionChanged -= OnSessionChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        _dialogs.PropertyChanged -= OnDialogsChanged;
    }

    [RelayCommand(CanExecute = nameof(IsLanguageSwitchEnabled))]
    private Task SetLanguageAsync(string language) => _languages.SwitchAsync(language);

    private bool CanUseSession() => _sessions is not null && IsSignedIn;

    /// <summary>User menu: lock the session (Ctrl+L).</summary>
    [RelayCommand(CanExecute = nameof(CanUseSession))]
    private Task LockAsync() => _sessions!.LockAsync();

    /// <summary>User menu: sign out and return to the sign-in screen.</summary>
    [RelayCommand(CanExecute = nameof(CanUseSession))]
    private Task SignOutAsync() => _sessions!.SignOutAsync();

    /// <summary>User menu: change the signed-in user's own password.</summary>
    [RelayCommand(CanExecute = nameof(CanUseSession))]
    private Task ChangePasswordAsync() => _sessions!.ChangePasswordAsync();

    private void Refresh()
    {
        StoreName = _display.StoreName;
        BreadcrumbDetail = (_navigation.Current as IHasBreadcrumb)?.BreadcrumbDetail;
        Breadcrumb = _navigation.CurrentDestination is { } destination ? LocalizedText.Of(destination.LabelKey) : null;
        ShiftText = _shift.Current;
        UserName = _session.Session?.Username;
        IsLanguageSwitchEnabled = _languages.CanSwitch;
        RefreshLicense(_license.Current);
        RefreshLanguages();
    }

    private void RefreshLicense(LicenseSnapshot snapshot)
    {
        var chip = LicensePresentation.ChipFor(snapshot, _time.GetUtcNow());
        LicenseChipText = chip?.Text;
        LicenseChipTone = chip?.Tone ?? BadgeTone.Neutral;
    }

    private void RefreshLanguages()
    {
        Languages.Clear();
        foreach (var option in _languages.Options)
        {
            Languages.Add(option);
        }
    }

    private void OnDisplayChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => _ui.Post(() => StoreName = _display.StoreName);

    private void OnNavigated(object? sender, EventArgs e) => _ui.Post(() =>
    {
        BreadcrumbDetail = (_navigation.Current as IHasBreadcrumb)?.BreadcrumbDetail;
        Breadcrumb = _navigation.CurrentDestination is { } destination ? LocalizedText.Of(destination.LabelKey) : null;
    });

    private void OnLicenseChanged(object? sender, LicenseSnapshot snapshot) => _ui.Post(() => RefreshLicense(snapshot));

    private void OnShiftChanged(object? sender, EventArgs e) => _ui.Post(() => ShiftText = _shift.Current);

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(() => UserName = _session.Session?.Username);

    private void OnLanguageChanged(object? sender, EventArgs e) => _ui.Post(RefreshLanguages);

    private void OnDialogsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DialogHostViewModel.IsDialogOpen))
        {
            _ui.Post(() =>
            {
                IsLanguageSwitchEnabled = _languages.CanSwitch;
                SetLanguageCommand.NotifyCanExecuteChanged();
            });
        }
    }

    partial void OnIsLanguageSwitchEnabledChanged(bool value) => SetLanguageCommand.NotifyCanExecuteChanged();
}
