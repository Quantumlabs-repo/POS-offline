using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>Which panel of the sign-in screen is showing.</summary>
public enum LoginMode
{
    SignIn,
    Recover,
    RecoveryCodeIssued,
}

/// <summary>
/// The sign-in gate (SECURITY.md §5, §6.1; ROADMAP Phase 4): username and password, the language toggle, and the Owner
/// recovery flow ("Forgot Owner password"). The answer to a failed attempt is always the generic one from the Application
/// layer. On success the effective language (user preference or store default, U1) is applied and the result completes
/// the gate. Result = null means the application is shutting down.
/// </summary>
public sealed partial class LoginViewModel : GateViewModel<LoginResult>
{
    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;
    private readonly ILocalizationService _localization;
    private readonly LanguageSwitcher _languages;
    private readonly IDisplaySettings _display;
    private string? _chosenLanguage;

    public LoginViewModel(
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ILocalizationService localization,
        LanguageSwitcher languages,
        IDisplaySettings display)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(display);
        _dispatcher = dispatcher;
        _errors = errors;
        _localization = localization;
        _languages = languages;
        _display = display;
        _localization.LanguageChanged += OnLanguageChanged;
        RefreshLanguages();
    }

    /// <summary>The store name (user data) shown above the form; empty before the settings load.</summary>
    public string StoreName => _display.StoreName;

    public bool HasStoreName => !string.IsNullOrWhiteSpace(StoreName);

    public ObservableCollection<LanguageOption> Languages { get; } = [];

    [ObservableProperty]
    private LoginMode _mode;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private SecretText? _password;

    [ObservableProperty]
    private LocalizedText? _error;

    /// <summary>A neutral confirmation (for example after a successful recovery) shown above the form.</summary>
    [ObservableProperty]
    private LocalizedText? _notice;

    [ObservableProperty]
    private bool _isBusy;

    // Recovery
    [ObservableProperty]
    private string _recoveryCode = string.Empty;

    [ObservableProperty]
    private SecretText? _newPassword;

    [ObservableProperty]
    private SecretText? _confirmPassword;

    [ObservableProperty]
    private LocalizedText? _recoveryCodeError;

    [ObservableProperty]
    private LocalizedText? _newPasswordError;

    [ObservableProperty]
    private LocalizedText? _confirmPasswordError;

    /// <summary>The replacement recovery code, shown once after a successful recovery (display text, always left-to-right).</summary>
    [ObservableProperty]
    private string? _issuedRecoveryCode;

    [ObservableProperty]
    private bool _hasSavedRecoveryCode;

    [RelayCommand]
    private async Task SetLanguageAsync(string language)
    {
        if (await _languages.SwitchAsync(language))
        {
            _chosenLanguage = SupportedLanguages.Normalize(language);
        }
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        Error = null;
        Notice = null;
        if (string.IsNullOrWhiteSpace(Username) || Password is not { IsEmpty: false })
        {
            Error = LocalizedText.Of("Login.Error.Required");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(new LoginCommand(Username.Trim(), Password));
            if (result.IsFailure)
            {
                var presented = _errors.Present(result.Error);
                Error = presented.Inline ?? LocalizedText.Of("Login.Error.Required");
                return;
            }

            await ApplyLanguageAfterSignInAsync(result.Value.EffectiveLanguage);
            _localization.LanguageChanged -= OnLanguageChanged;
            Complete(result.Value);
        }
        finally
        {
            IsBusy = false;
            Password = null;
        }
    }

    [RelayCommand]
    private void ShowRecover()
    {
        Error = null;
        Notice = null;
        Password = null;
        RecoveryCode = string.Empty;
        ClearRecoveryErrors();
        Mode = LoginMode.Recover;
    }

    [RelayCommand]
    private void BackToSignIn()
    {
        Error = null;
        ClearRecoveryErrors();
        NewPassword = null;
        ConfirmPassword = null;
        IssuedRecoveryCode = null;
        HasSavedRecoveryCode = false;
        Mode = LoginMode.SignIn;
    }

    [RelayCommand]
    private async Task RecoverAsync()
    {
        Error = null;
        ClearRecoveryErrors();
        if (string.IsNullOrWhiteSpace(Username))
        {
            Error = LocalizedText.Of("Login.Error.Required");
            return;
        }

        if (string.IsNullOrWhiteSpace(RecoveryCode))
        {
            RecoveryCodeError = LocalizedText.Of("Login.Recover.Code.Required");
        }

        if (NewPassword is not { IsEmpty: false })
        {
            NewPasswordError = LocalizedText.Of("Password.New.Required");
        }
        else if (ConfirmPassword is null || !string.Equals(NewPassword.Reveal(), ConfirmPassword.Reveal(), StringComparison.Ordinal))
        {
            ConfirmPasswordError = LocalizedText.Of("Password.Confirm.Mismatch");
        }

        if (RecoveryCodeError is not null || NewPasswordError is not null || ConfirmPasswordError is not null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(
                new RecoverOwnerPasswordCommand(Username.Trim(), new SecretText(RecoveryCode), NewPassword!));
            if (result.IsFailure)
            {
                var presented = _errors.Present(result.Error);
                NewPasswordError = presented.First(nameof(RecoverOwnerPasswordCommand.NewPassword));
                RecoveryCodeError = presented.First(nameof(RecoverOwnerPasswordCommand.RecoveryCode));
                Error = NewPasswordError is null && RecoveryCodeError is null ? presented.Inline : null;
                return;
            }

            IssuedRecoveryCode = result.Value.NewRecoveryCode.Reveal();
            RecoveryCode = string.Empty;
            Mode = LoginMode.RecoveryCodeIssued;
        }
        finally
        {
            IsBusy = false;
            NewPassword = null;
            ConfirmPassword = null;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSavedRecoveryCode))]
    private void FinishRecovery()
    {
        IssuedRecoveryCode = null;
        HasSavedRecoveryCode = false;
        Mode = LoginMode.SignIn;
        Notice = LocalizedText.Of("Login.Recover.Done");
    }

    partial void OnHasSavedRecoveryCodeChanged(bool value) => FinishRecoveryCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// DESIGN-SYSTEM §13.11: a language chosen on this screen is an explicit choice and becomes the user's preference
    /// (<see cref="ChangeOwnLanguageCommand"/>); otherwise the shell opens in the effective language (preference or store default).
    /// </summary>
    private async Task ApplyLanguageAfterSignInAsync(string effectiveLanguage)
    {
        if (_chosenLanguage is { } chosen && !string.Equals(chosen, effectiveLanguage, StringComparison.Ordinal))
        {
            var saved = await _dispatcher.SendAsync(new ChangeOwnLanguageCommand(chosen));
            if (saved.IsSuccess)
            {
                ApplyLanguage(chosen);
                return;
            }
        }

        ApplyLanguage(effectiveLanguage);
    }

    private void ApplyLanguage(string language)
    {
        if (SupportedLanguages.Normalize(language) is { } code && !string.Equals(code, _localization.CurrentLanguage, StringComparison.Ordinal))
        {
            _localization.SetLanguage(code);
        }
    }

    private void ClearRecoveryErrors()
    {
        RecoveryCodeError = null;
        NewPasswordError = null;
        ConfirmPasswordError = null;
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
