using CommunityToolkit.Mvvm.ComponentModel;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// The own-password-change form shared by the forced change after a temporary password and the voluntary change
/// dialog (SECURITY.md §5.3). Passwords are <see cref="SecretText"/> set by the view's password box; they are cleared
/// after every attempt. The policy is enforced by the Application handler; this form only checks presence and match.
/// </summary>
public sealed partial class PasswordChangeForm(IDispatcher dispatcher, IErrorPresenter errors) : ObservableObject
{
    [ObservableProperty]
    private SecretText? _currentPassword;

    [ObservableProperty]
    private SecretText? _newPassword;

    [ObservableProperty]
    private SecretText? _confirmPassword;

    [ObservableProperty]
    private LocalizedText? _currentPasswordError;

    [ObservableProperty]
    private LocalizedText? _newPasswordError;

    [ObservableProperty]
    private LocalizedText? _confirmPasswordError;

    [ObservableProperty]
    private LocalizedText? _error;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Validates, dispatches <see cref="ChangeOwnPasswordCommand"/> and returns true when the password changed.</summary>
    public async Task<bool> SubmitAsync(CancellationToken ct = default)
    {
        ClearErrors();
        if (CurrentPassword is not { IsEmpty: false })
        {
            CurrentPasswordError = LocalizedText.Of("Password.Current.Required");
        }

        if (NewPassword is not { IsEmpty: false })
        {
            NewPasswordError = LocalizedText.Of("Password.New.Required");
        }
        else if (ConfirmPassword is null || !string.Equals(NewPassword.Reveal(), ConfirmPassword.Reveal(), StringComparison.Ordinal))
        {
            ConfirmPasswordError = LocalizedText.Of("Password.Confirm.Mismatch");
        }

        if (CurrentPasswordError is not null || NewPasswordError is not null || ConfirmPasswordError is not null)
        {
            return false;
        }

        IsBusy = true;
        try
        {
            var result = await dispatcher.SendAsync(new ChangeOwnPasswordCommand(CurrentPassword!, NewPassword!), ct);
            if (result.IsSuccess)
            {
                return true;
            }

            Apply(errors.Present(result.Error));
            return false;
        }
        finally
        {
            IsBusy = false;
            CurrentPassword = null;
            NewPassword = null;
            ConfirmPassword = null;
        }
    }

    private void Apply(PresentedError presented)
    {
        CurrentPasswordError = presented.First(nameof(ChangeOwnPasswordCommand.CurrentPassword));
        NewPasswordError = presented.First(nameof(ChangeOwnPasswordCommand.NewPassword));
        Error = presented.Inline;
        if (presented.Inline is { Key: "Error." + IdentityErrorCodes.CurrentPasswordIncorrect })
        {
            CurrentPasswordError = presented.Inline;
            Error = null;
        }

        if (CurrentPasswordError is null && NewPasswordError is null && Error is null)
        {
            Error = LocalizedText.Of("Password.Change.Failed");
        }
    }

    private void ClearErrors()
    {
        CurrentPasswordError = null;
        NewPasswordError = null;
        ConfirmPasswordError = null;
        Error = null;
    }
}
