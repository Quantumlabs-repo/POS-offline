using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// The first-run wizard (SECURITY.md §5.6, DEPLOYMENT.md §7): store information, currency, the Owner account, then the
/// one-time display of the Owner recovery code with an "I have saved it" confirmation. Steps 1 to 3 commit together in
/// <see cref="CreateInitialOwnerCommand"/>. The wizard has the same language toggle as the sign-in screen. It does not
/// sign anyone in: the login gate follows. Result true = setup completed.
/// </summary>
public sealed partial class FirstRunWizardViewModel : GateViewModel<bool>
{
    private const string SetupField = nameof(CreateInitialOwnerCommand.Setup);

    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;
    private readonly ILocalizationService _localization;
    private readonly LanguageSwitcher _languages;

    public FirstRunWizardViewModel(
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ILocalizationService localization,
        LanguageSwitcher languages,
        IReadOnlyList<TimeZoneOption> timeZones,
        string? defaultTimeZoneId)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(timeZones);
        _dispatcher = dispatcher;
        _errors = errors;
        _localization = localization;
        _languages = languages;
        TimeZones = timeZones;
        _selectedTimeZone = timeZones.FirstOrDefault(zone => zone.Id == defaultTimeZoneId) ?? timeZones.FirstOrDefault();
        _selectedPreset = CurrencyPreset.All[0];
        ApplyPreset(_selectedPreset);
        _localization.LanguageChanged += OnLanguageChanged;
        RefreshLanguages();
        _defaultUiLanguage = SupportedLanguages.Normalize(_localization.CurrentLanguage) ?? SupportedLanguages.English;
    }

    public IReadOnlyList<TimeZoneOption> TimeZones { get; }

    public IReadOnlyList<CurrencyPreset> Presets => CurrencyPreset.All;

    public IReadOnlyList<CurrencySymbolPosition> SymbolPositions { get; } = [CurrencySymbolPosition.Prefix, CurrencySymbolPosition.Suffix];

    public ObservableCollection<LanguageOption> Languages { get; } = [];

    /// <summary>The 1-based number of the visible step, for the "Step 2 of 4" label.</summary>
    public int StepNumber => (int)Step + 1;

    public int StepCount => 4;

    /// <summary>"Step 2 of 4".</summary>
    public LocalizedText StepLabel => new("FirstRun.Step", new Dictionary<string, object> { ["step"] = StepNumber, ["count"] = StepCount });

    public bool IsStoreStep => Step == FirstRunStep.Store;

    public bool IsCurrencyStep => Step == FirstRunStep.Currency;

    public bool IsOwnerStep => Step == FirstRunStep.Owner;

    public bool IsRecoveryStep => Step == FirstRunStep.RecoveryCode;

    public bool CanGoBack => Step is FirstRunStep.Currency or FirstRunStep.Owner;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepNumber), nameof(StepLabel), nameof(IsStoreStep), nameof(IsCurrencyStep), nameof(IsOwnerStep), nameof(IsRecoveryStep), nameof(CanGoBack))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand))]
    private FirstRunStep _step;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private LocalizedText? _error;

    // Step 1: store
    [ObservableProperty]
    private string _storeName = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private TimeZoneOption? _selectedTimeZone;

    /// <summary>The store default UI language (en | ar), also the receipt language until Settings offers a separate choice.</summary>
    [ObservableProperty]
    private string _defaultUiLanguage;

    [ObservableProperty]
    private LocalizedText? _storeNameError;

    [ObservableProperty]
    private LocalizedText? _timeZoneError;

    // Step 2: currency
    [ObservableProperty]
    private CurrencyPreset? _selectedPreset;

    [ObservableProperty]
    private string _currencyCode = string.Empty;

    [ObservableProperty]
    private string _currencySymbol = string.Empty;

    [ObservableProperty]
    private CurrencySymbolPosition _symbolPosition;

    [ObservableProperty]
    private string _minorUnits = "2";

    [ObservableProperty]
    private string _decimalSeparator = ".";

    [ObservableProperty]
    private string _groupSeparator = ",";

    [ObservableProperty]
    private string _denominations = string.Empty;

    [ObservableProperty]
    private LocalizedText? _currencyError;

    // Step 3: owner
    [ObservableProperty]
    private string _username = "owner";

    [ObservableProperty]
    private string _displayName = string.Empty;

    [ObservableProperty]
    private SecretText? _password;

    [ObservableProperty]
    private SecretText? _confirmPassword;

    [ObservableProperty]
    private LocalizedText? _usernameError;

    [ObservableProperty]
    private LocalizedText? _displayNameError;

    [ObservableProperty]
    private LocalizedText? _passwordError;

    [ObservableProperty]
    private LocalizedText? _confirmPasswordError;

    // Step 4: recovery code
    /// <summary>The Owner recovery code, shown once (display text, always left-to-right).</summary>
    [ObservableProperty]
    private string? _recoveryCode;

    [ObservableProperty]
    private bool _hasSavedRecoveryCode;

    partial void OnSelectedPresetChanged(CurrencyPreset? value)
    {
        if (value is not null)
        {
            ApplyPreset(value);
        }
    }

    partial void OnHasSavedRecoveryCodeChanged(bool value) => FinishCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private Task SetLanguageAsync(string language) => _languages.SwitchAsync(language);

    [RelayCommand]
    private void Next()
    {
        Error = null;
        if (Step == FirstRunStep.Store && ValidateStore())
        {
            Step = FirstRunStep.Currency;
        }
        else if (Step == FirstRunStep.Currency && ValidateCurrency())
        {
            Step = FirstRunStep.Owner;
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        Error = null;
        Step = Step == FirstRunStep.Owner ? FirstRunStep.Currency : FirstRunStep.Store;
    }

    /// <summary>The Owner step's primary action: validates and creates the store settings and the Owner.</summary>
    [RelayCommand]
    private async Task CreateAsync()
    {
        Error = null;
        if (!ValidateStore())
        {
            Step = FirstRunStep.Store;
            return;
        }

        if (!ValidateCurrency())
        {
            Step = FirstRunStep.Currency;
            return;
        }

        if (!ValidateOwner())
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(new CreateInitialOwnerCommand(
                BuildSetup(), Username.Trim(), DisplayName.Trim(), Password!, null));
            if (result.IsFailure)
            {
                ApplyFailure(result.Error);
                return;
            }

            RecoveryCode = result.Value.RecoveryCode.Reveal();
            Step = FirstRunStep.RecoveryCode;
        }
        finally
        {
            IsBusy = false;
            Password = null;
            ConfirmPassword = null;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSavedRecoveryCode))]
    private void Finish()
    {
        RecoveryCode = null;
        _localization.LanguageChanged -= OnLanguageChanged;
        Complete(true);
    }

    private InitialBusinessSetup BuildSetup()
    {
        var language = SupportedLanguages.Normalize(DefaultUiLanguage) ?? SupportedLanguages.English;
        _ = int.TryParse(MinorUnits, NumberStyles.None, CultureInfo.InvariantCulture, out var minorUnits);
        return new InitialBusinessSetup(
            new StoreSettings(StoreName.Trim(), Address.Trim(), Phone.Trim(), SelectedTimeZone?.Id ?? string.Empty, language),
            new CurrencySettings(
                CurrencyCode.Trim().ToUpperInvariant(), CurrencySymbol.Trim(), SymbolPosition, minorUnits,
                DecimalSeparator, GroupSeparator, ParseDenominations(Denominations)),
            language);
    }

    private bool ValidateStore()
    {
        StoreNameError = string.IsNullOrWhiteSpace(StoreName) ? LocalizedText.Of("FirstRun.Store.Name.Required") : null;
        TimeZoneError = SelectedTimeZone is null ? LocalizedText.Of("FirstRun.Store.TimeZone.Required") : null;
        return StoreNameError is null && TimeZoneError is null;
    }

    private bool ValidateCurrency()
    {
        var valid = CurrencyCode.Trim().Length == 3
                    && !string.IsNullOrWhiteSpace(CurrencySymbol)
                    && int.TryParse(MinorUnits, NumberStyles.None, CultureInfo.InvariantCulture, out var units) && units <= 3
                    && DecimalSeparator.Length == 1 && GroupSeparator.Length == 1 && DecimalSeparator != GroupSeparator
                    && (string.IsNullOrWhiteSpace(Denominations) || ParseDenominations(Denominations) is not null);
        CurrencyError = valid ? null : LocalizedText.Of("FirstRun.Currency.Invalid");
        return valid;
    }

    private bool ValidateOwner()
    {
        UsernameError = string.IsNullOrWhiteSpace(Username) ? LocalizedText.Of("FirstRun.Owner.Username.Required") : null;
        DisplayNameError = string.IsNullOrWhiteSpace(DisplayName) ? LocalizedText.Of("FirstRun.Owner.DisplayName.Required") : null;
        PasswordError = Password is { IsEmpty: false } ? null : LocalizedText.Of("Password.New.Required");
        ConfirmPasswordError = PasswordError is null
                               && (ConfirmPassword is null || !string.Equals(Password!.Reveal(), ConfirmPassword.Reveal(), StringComparison.Ordinal))
            ? LocalizedText.Of("Password.Confirm.Mismatch")
            : null;
        return UsernameError is null && DisplayNameError is null && PasswordError is null && ConfirmPasswordError is null;
    }

    private void ApplyFailure(Error error)
    {
        var presented = _errors.Present(error);
        StoreNameError = presented.First($"{SetupField}.Store.Name") ?? presented.FirstUnder($"{SetupField}.Store");
        CurrencyError = presented.FirstUnder($"{SetupField}.Currency");
        UsernameError = presented.First(nameof(CreateInitialOwnerCommand.Username));
        DisplayNameError = presented.First(nameof(CreateInitialOwnerCommand.DisplayName));
        PasswordError = presented.First(nameof(CreateInitialOwnerCommand.Password));
        if (StoreNameError is not null)
        {
            Step = FirstRunStep.Store;
        }
        else if (CurrencyError is not null)
        {
            Step = FirstRunStep.Currency;
        }

        Error = presented.Inline;
        if (StoreNameError is null && CurrencyError is null && UsernameError is null && DisplayNameError is null
            && PasswordError is null && Error is null)
        {
            Error = LocalizedText.Of("FirstRun.Failed");
        }
    }

    private void ApplyPreset(CurrencyPreset preset)
    {
        CurrencyCode = preset.Code;
        CurrencySymbol = preset.Symbol;
        SymbolPosition = preset.Position;
        MinorUnits = preset.MinorUnits.ToString(CultureInfo.InvariantCulture);
        Denominations = preset.Denominations;
        DecimalSeparator = ".";
        GroupSeparator = ",";
    }

    /// <summary>Parses "1, 5, 10"; null when a value is not a positive number or the list is not strictly ascending.</summary>
    internal static IReadOnlyList<decimal>? ParseDenominations(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var values = new List<decimal>();
        foreach (var part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!decimal.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                || value <= 0m || (values.Count > 0 && value <= values[^1]))
            {
                return null;
            }

            values.Add(value);
        }

        return values.Count == 0 ? null : values;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLanguages();

    private void RefreshLanguages()
    {
        Languages.Clear();
        foreach (var option in _languages.Options)
        {
            Languages.Add(option);
        }
    }
}
