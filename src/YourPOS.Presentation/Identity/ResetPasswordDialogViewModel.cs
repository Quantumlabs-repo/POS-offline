using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Admin password reset of another user (SECURITY.md §7.3): the admin chooses a temporary password (the user must change
/// it at the next sign-in) and confirms with their own password (step-up).
/// </summary>
public sealed partial class ResetPasswordDialogViewModel : StepUpDialogBase
{
    private readonly IDispatcher _dispatcher;
    private readonly Guid _userId;

    public ResetPasswordDialogViewModel(
        Guid userId, string userDisplayName, IDispatcher dispatcher, IErrorPresenter errors, ICurrentUser currentUser)
        : base(LocalizedText.Of("Users.Reset.Title"), DialogSize.Form, dispatcher, errors, currentUser)
    {
        _userId = userId;
        _dispatcher = dispatcher;
        UserDisplayName = userDisplayName;
    }

    /// <summary>The target's display name (user data).</summary>
    public string UserDisplayName { get; }

    [ObservableProperty]
    private SecretText? _temporaryPassword;

    [ObservableProperty]
    private SecretText? _confirmPassword;

    [ObservableProperty]
    private LocalizedText? _temporaryPasswordError;

    [ObservableProperty]
    private LocalizedText? _confirmPasswordError;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        TemporaryPasswordError = null;
        ConfirmPasswordError = null;
        if (TemporaryPassword is not { IsEmpty: false })
        {
            TemporaryPasswordError = LocalizedText.Of("Password.Temporary.Required");
            return;
        }

        if (ConfirmPassword is null || !string.Equals(TemporaryPassword.Reveal(), ConfirmPassword.Reveal(), StringComparison.Ordinal))
        {
            ConfirmPasswordError = LocalizedText.Of("Password.Confirm.Mismatch");
            return;
        }

        var temporary = TemporaryPassword;
        try
        {
            await RunWithStepUpAsync(
                PermissionCodes.UsersManage,
                nameof(ResetUserPasswordCommand),
                async grant => await _dispatcher.SendAsync(new ResetUserPasswordCommand(_userId, temporary, grant)));
        }
        finally
        {
            TemporaryPassword = null;
            ConfirmPassword = null;
        }
    }

    [RelayCommand]
    private void Dismiss() => Cancel();

    protected override void ApplyFailure(YourPOS.Application.Common.Error error)
    {
        var presented = Errors.Present(error);
        TemporaryPasswordError = presented.First(nameof(ResetUserPasswordCommand.TemporaryPassword));
        Error = TemporaryPasswordError is null ? presented.Inline ?? LocalizedText.Of("StepUp.Failed") : null;
    }
}
