using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Create or edit a user (SECURITY.md §7.3). Creating needs a temporary password the user must change at first sign-in;
/// editing changes display name, role and preferred language (never one's own role). Both confirm with the signed-in
/// user's password (step-up). A Manager can only pick the Cashier role; the Application layer enforces it too.
/// </summary>
public sealed partial class UserEditorDialogViewModel : StepUpDialogBase
{
    private readonly IDispatcher _dispatcher;
    private readonly UserSummary? _existing;

    public UserEditorDialogViewModel(
        UserSummary? existing,
        IReadOnlyList<RoleSummary> roles,
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ICurrentUser currentUser)
        : base(LocalizedText.Of(existing is null ? "Users.Create.Title" : "Users.Edit.Title"), DialogSize.Form, dispatcher, errors, currentUser)
    {
        ArgumentNullException.ThrowIfNull(roles);
        _dispatcher = dispatcher;
        _existing = existing;
        IsEdit = existing is not null;
        var isSelf = existing is not null && existing.Id == currentUser.UserId;
        var canAssignAny = currentUser.RoleId == YourPOS.Domain.Identity.SystemRoles.OwnerId;
        Roles = [.. roles.Where(role => canAssignAny || role.Id == YourPOS.Domain.Identity.SystemRoles.CashierId).Select(RoleOption.From)];
        if (existing is not null && Roles.All(role => role.Id != existing.RoleId))
        {
            Roles = [.. Roles, new RoleOption(existing.RoleId, RoleOption.LabelFor(existing.RoleId, roles.Select(RoleOption.From)))];
        }

        CanChangeRole = !isSelf && Roles.Count > 1;
        _username = existing?.Username ?? string.Empty;
        _displayName = existing?.DisplayName ?? string.Empty;
        _selectedRole = Roles.FirstOrDefault(role => role.Id == existing?.RoleId) ?? Roles.FirstOrDefault(role => role.Id == YourPOS.Domain.Identity.SystemRoles.CashierId) ?? Roles.FirstOrDefault();
        _selectedLanguage = LanguageChoice.For(existing?.PreferredLanguage);
    }

    public bool IsEdit { get; }

    public bool IsCreate => !IsEdit;

    public IReadOnlyList<RoleOption> Roles { get; }

    public IReadOnlyList<LanguageChoice> Languages => LanguageChoice.All;

    /// <summary>False when editing oneself or when only one role may be assigned.</summary>
    public bool CanChangeRole { get; }

    [ObservableProperty]
    private string _username;

    [ObservableProperty]
    private string _displayName;

    [ObservableProperty]
    private RoleOption? _selectedRole;

    [ObservableProperty]
    private LanguageChoice _selectedLanguage;

    [ObservableProperty]
    private SecretText? _temporaryPassword;

    [ObservableProperty]
    private SecretText? _confirmPassword;

    [ObservableProperty]
    private LocalizedText? _usernameError;

    [ObservableProperty]
    private LocalizedText? _displayNameError;

    [ObservableProperty]
    private LocalizedText? _temporaryPasswordError;

    [ObservableProperty]
    private LocalizedText? _confirmPasswordError;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        ClearFieldErrors();
        UsernameError = IsCreate && string.IsNullOrWhiteSpace(Username) ? LocalizedText.Of("FirstRun.Owner.Username.Required") : null;
        DisplayNameError = string.IsNullOrWhiteSpace(DisplayName) ? LocalizedText.Of("FirstRun.Owner.DisplayName.Required") : null;
        if (IsCreate)
        {
            TemporaryPasswordError = TemporaryPassword is { IsEmpty: false } ? null : LocalizedText.Of("Password.Temporary.Required");
            ConfirmPasswordError = TemporaryPasswordError is null
                                   && (ConfirmPassword is null || !string.Equals(TemporaryPassword!.Reveal(), ConfirmPassword.Reveal(), StringComparison.Ordinal))
                ? LocalizedText.Of("Password.Confirm.Mismatch")
                : null;
        }

        if (UsernameError is not null || DisplayNameError is not null || TemporaryPasswordError is not null || ConfirmPasswordError is not null
            || SelectedRole is null)
        {
            return;
        }

        var role = SelectedRole;
        var language = SelectedLanguage.Code;
        var temporary = TemporaryPassword;
        var name = DisplayName.Trim();
        try
        {
            if (_existing is null)
            {
                await RunWithStepUpAsync(
                    PermissionCodes.UsersManage,
                    nameof(CreateUserCommand),
                    async grant => await _dispatcher.SendAsync(
                        new CreateUserCommand(Username.Trim(), name, role.Id, temporary!, language, grant)));
            }
            else
            {
                var id = _existing.Id;
                await RunWithStepUpAsync(
                    PermissionCodes.UsersManage,
                    nameof(UpdateUserCommand),
                    async grant => await _dispatcher.SendAsync(new UpdateUserCommand(id, name, role.Id, language, grant)));
            }
        }
        finally
        {
            TemporaryPassword = null;
            ConfirmPassword = null;
        }
    }

    [RelayCommand]
    private void Dismiss() => Cancel();

    protected override void ApplyFailure(Error error)
    {
        var presented = Errors.Present(error);
        UsernameError = presented.First(nameof(CreateUserCommand.Username));
        DisplayNameError = presented.First(nameof(CreateUserCommand.DisplayName));
        TemporaryPasswordError = presented.First(nameof(CreateUserCommand.TemporaryPassword));
        if (error.Code == IdentityErrorCodes.DuplicateUsername)
        {
            UsernameError = presented.Inline;
            Error = null;
            return;
        }

        Error = UsernameError is null && DisplayNameError is null && TemporaryPasswordError is null
            ? presented.Inline ?? LocalizedText.Of("StepUp.Failed")
            : null;
    }

    private void ClearFieldErrors()
    {
        UsernameError = null;
        DisplayNameError = null;
        TemporaryPasswordError = null;
        ConfirmPasswordError = null;
    }
}
