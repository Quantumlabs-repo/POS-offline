using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// The compact Register header (DESIGN-SYSTEM §8.3, 44 DIP): store name, "Register", shift indicator, user menu (name
/// and Language), license chip when not Full, the keyboard input-language chip (only with several Windows input
/// languages), the HH:mm clock, and the "Back office" button (only when the user may leave Register).
/// </summary>
public sealed partial class RegisterHeaderViewModel : ObservableObject, IDisposable
{
    private readonly IDisplaySettings _display;
    private readonly ILicenseState _license;
    private readonly IShiftStatusProvider _shift;
    private readonly UserSessionContext _session;
    private readonly IInputLanguageMonitor _inputLanguage;
    private readonly ILocalizationService _localization;
    private readonly LanguageSwitcher _languages;
    private readonly DialogHostViewModel _dialogs;
    private readonly IUiThread _ui;
    private readonly TimeProvider _time;
    private ITimer? _clockTimer;

    public RegisterHeaderViewModel(
        IDisplaySettings display,
        ILicenseState license,
        IShiftStatusProvider shift,
        UserSessionContext session,
        IInputLanguageMonitor inputLanguage,
        ILocalizationService localization,
        LanguageSwitcher languages,
        DialogHostViewModel dialogs,
        IUiThread ui,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(license);
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(inputLanguage);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _display = display;
        _license = license;
        _shift = shift;
        _session = session;
        _inputLanguage = inputLanguage;
        _localization = localization;
        _languages = languages;
        _dialogs = dialogs;
        _ui = ui;
        _time = time;

        _display.PropertyChanged += OnDisplayChanged;
        _license.Changed += OnLicenseChanged;
        _shift.Changed += OnShiftChanged;
        _session.SessionChanged += OnSessionChanged;
        _inputLanguage.Changed += OnInputLanguageChanged;
        _localization.LanguageChanged += OnLanguageChanged;
        _dialogs.PropertyChanged += OnDialogsChanged;

        Refresh();
        StartClock();
    }

    [ObservableProperty]
    private string _storeName = string.Empty;

    [ObservableProperty]
    private LocalizedText? _shiftText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLicenseChip))]
    private LocalizedText? _licenseChipText;

    [ObservableProperty]
    private BadgeTone _licenseChipTone;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn))]
    private string? _userName;

    /// <summary>The input-language chip text ("EN"/"AR"); shown only when <see cref="ShowInputLanguage"/>.</summary>
    [ObservableProperty]
    private string? _inputLanguageTag;

    [ObservableProperty]
    private bool _showInputLanguage;

    /// <summary>The HH:mm clock, a <see cref="LocalizedText"/> with a time argument so it follows the formatting culture.</summary>
    [ObservableProperty]
    private LocalizedText _clock = LocalizedText.Of("Shell.Clock.Time");

    /// <summary>True when the user may go to the back office (the shell sets it from the permitted destinations).</summary>
    [ObservableProperty]
    private bool _canGoToBackOffice;

    [ObservableProperty]
    private bool _isLanguageSwitchEnabled = true;

    public bool HasLicenseChip => LicenseChipText is not null;

    public bool IsSignedIn => UserName is not null;

    public ObservableCollection<LanguageOption> Languages { get; } = [];

    public void Dispose()
    {
        _display.PropertyChanged -= OnDisplayChanged;
        _license.Changed -= OnLicenseChanged;
        _shift.Changed -= OnShiftChanged;
        _session.SessionChanged -= OnSessionChanged;
        _inputLanguage.Changed -= OnInputLanguageChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        _dialogs.PropertyChanged -= OnDialogsChanged;
        _clockTimer?.Dispose();
    }

    [RelayCommand(CanExecute = nameof(IsLanguageSwitchEnabled))]
    private Task SetLanguageAsync(string language) => _languages.SwitchAsync(language);

    partial void OnIsLanguageSwitchEnabledChanged(bool value) => SetLanguageCommand.NotifyCanExecuteChanged();

    /// <summary>Updates <see cref="Clock"/> from the time provider (also called by the minute timer).</summary>
    public void UpdateClock() => Clock = LocalizedText.Of("Shell.Clock.Time") with
    {
        Args = new Dictionary<string, object> { ["time"] = _time.GetLocalNow() },
    };

    private void Refresh()
    {
        StoreName = _display.StoreName;
        ShiftText = _shift.Current;
        UserName = _session.Session?.Username;
        IsLanguageSwitchEnabled = _languages.CanSwitch;
        RefreshLicense(_license.Current);
        RefreshInputLanguage();
        RefreshLanguages();
        UpdateClock();
    }

    private void StartClock()
    {
        // First tick at the next minute boundary, then every minute (the clock shows HH:mm only).
        var now = _time.GetLocalNow();
        var untilNextMinute = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromTicks(now.Ticks % TimeSpan.TicksPerSecond);
        _clockTimer = _time.CreateTimer(_ => _ui.Post(UpdateClock), null, untilNextMinute, TimeSpan.FromMinutes(1));
    }

    private void RefreshLicense(LicenseSnapshot snapshot)
    {
        var chip = LicensePresentation.ChipFor(snapshot, _time.GetUtcNow());
        LicenseChipText = chip?.Text;
        LicenseChipTone = chip?.Tone ?? BadgeTone.Neutral;
    }

    private void RefreshInputLanguage()
    {
        InputLanguageTag = _inputLanguage.CurrentLanguageTag;
        ShowInputLanguage = _inputLanguage.HasMultipleLanguages && !string.IsNullOrWhiteSpace(_inputLanguage.CurrentLanguageTag);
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

    private void OnLicenseChanged(object? sender, LicenseSnapshot snapshot) => _ui.Post(() => RefreshLicense(snapshot));

    private void OnShiftChanged(object? sender, EventArgs e) => _ui.Post(() => ShiftText = _shift.Current);

    private void OnSessionChanged(object? sender, EventArgs e) => _ui.Post(() => UserName = _session.Session?.Username);

    private void OnInputLanguageChanged(object? sender, EventArgs e) => _ui.Post(RefreshInputLanguage);

    private void OnLanguageChanged(object? sender, EventArgs e) => _ui.Post(() =>
    {
        RefreshLanguages();
        UpdateClock();
    });

    private void OnDialogsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DialogHostViewModel.IsDialogOpen))
        {
            _ui.Post(() => IsLanguageSwitchEnabled = _languages.CanSwitch);
        }
    }
}
