using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Base of the dialogs whose action needs step-up re-authentication (SECURITY.md §6.5): the dialog carries a "Your
/// password" field, obtains a one-time grant for the target command with <see cref="RequestOverrideCommand"/> (approver =
/// the signed-in user) and then runs the action with the grant id. Dialogs never stack (DialogHostViewModel), so the
/// password is part of the form instead of a second prompt. Result true = the action succeeded.
/// </summary>
public abstract partial class StepUpDialogBase : DialogViewModel<bool>
{
    private readonly IDispatcher _dispatcher;
    private readonly ICurrentUser _currentUser;

    protected StepUpDialogBase(
        LocalizedText title, DialogSize size, IDispatcher dispatcher, IErrorPresenter errors, ICurrentUser currentUser)
        : base(title, size)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(currentUser);
        _dispatcher = dispatcher;
        Errors = errors;
        _currentUser = currentUser;
    }

    protected IErrorPresenter Errors { get; }

    /// <summary>The signed-in user's own password ("Your password").</summary>
    [ObservableProperty]
    private SecretText? _stepUpPassword;

    [ObservableProperty]
    private LocalizedText? _stepUpPasswordError;

    /// <summary>A failure that belongs to no field.</summary>
    [ObservableProperty]
    private LocalizedText? _error;

    /// <summary>
    /// Obtains the grant, runs <paramref name="action"/> and closes the dialog with true on success. Failures stay in the
    /// dialog: a wrong password or lockout under the password field, other errors through <see cref="ApplyFailure"/>.
    /// Returns whether the action succeeded.
    /// </summary>
    protected async Task<bool> RunWithStepUpAsync(string permission, string requestName, Func<Guid, Task<Result>> action)
    {
        Error = null;
        StepUpPasswordError = null;
        if (StepUpPassword is not { IsEmpty: false })
        {
            StepUpPasswordError = LocalizedText.Of("StepUp.Password.Required");
            return false;
        }

        IsBusy = true;
        try
        {
            var grant = await _dispatcher.SendAsync(
                new RequestOverrideCommand(permission, requestName, _currentUser.Username ?? string.Empty, StepUpPassword));
            if (grant.IsFailure)
            {
                var presented = Errors.Present(grant.Error);
                StepUpPasswordError = presented.Inline ?? LocalizedText.Of("StepUp.Failed");
                return false;
            }

            var outcome = await action(grant.Value.GrantId);
            if (outcome.IsFailure)
            {
                ApplyFailure(outcome.Error);
                return false;
            }

            Close(true);
            return true;
        }
        finally
        {
            IsBusy = false;
            StepUpPassword = null;
        }
    }

    /// <summary>Shows <paramref name="error"/>: field errors on their fields (override), the rest inline.</summary>
    protected virtual void ApplyFailure(Error error)
    {
        var presented = Errors.Present(error);
        Error = presented.Inline ?? LocalizedText.Of("StepUp.Failed");
    }

    public override bool DefaultIsSafe => false;
}

/// <summary>
/// "Confirm with your password" for a single destructive or high-impact action on a user (disable, enable): a message, the
/// password field and the action. Disable is destructive: initial focus and Esc choose the safe button.
/// </summary>
public sealed partial class ConfirmWithPasswordDialogViewModel : StepUpDialogBase
{
    private readonly string _permission;
    private readonly string _requestName;
    private readonly Func<Guid, Task<Result>> _action;
    private readonly bool _isDestructive;

    public ConfirmWithPasswordDialogViewModel(
        LocalizedText title,
        LocalizedText message,
        LocalizedText confirmLabel,
        bool isDestructive,
        string permission,
        string requestName,
        Func<Guid, Task<Result>> action,
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ICurrentUser currentUser)
        : base(title, DialogSize.Confirm, dispatcher, errors, currentUser)
    {
        Message = message;
        ConfirmLabel = confirmLabel;
        _isDestructive = isDestructive;
        _permission = permission;
        _requestName = requestName;
        _action = action;
    }

    public LocalizedText Message { get; }

    public LocalizedText ConfirmLabel { get; }

    public bool IsDestructive => _isDestructive;

    [RelayCommand]
    private Task ConfirmAsync() => RunWithStepUpAsync(_permission, _requestName, _action);

    [RelayCommand]
    private void Dismiss() => Cancel();
}
