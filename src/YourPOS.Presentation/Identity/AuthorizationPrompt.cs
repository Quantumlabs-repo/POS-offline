using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Asks for the one-time grant a protected action needs (SECURITY.md §6.5) for the phases that own such actions
/// (discount override, reprint, refunds...): a step-up asks the signed-in user for their own password; a manager override
/// asks for a manager's username and password. The returned grant id goes on the re-submitted command
/// (<c>IGrantBearer.GrantId</c>); it is single use and valid for 60 seconds. Null = cancelled.
/// </summary>
public interface IAuthorizationPrompt
{
    Task<Guid?> RequestStepUpAsync(string permission, string requestName, LocalizedText actionDescription, CancellationToken ct = default);

    Task<Guid?> RequestOverrideAsync(string permission, string requestName, LocalizedText actionDescription, CancellationToken ct = default);
}

/// <summary>The authorization dialog: password only (step-up) or approver username and password (override). Result = grant id.</summary>
public sealed partial class AuthorizationDialogViewModel : DialogViewModel<Guid?>
{
    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;
    private readonly string _permission;
    private readonly string _requestName;
    private readonly ICurrentUser _currentUser;

    public AuthorizationDialogViewModel(
        bool isOverride,
        string permission,
        string requestName,
        LocalizedText actionDescription,
        IDispatcher dispatcher,
        IErrorPresenter errors,
        ICurrentUser currentUser)
        : base(LocalizedText.Of(isOverride ? "Authorize.Override.Title" : "Authorize.StepUp.Title"), DialogSize.Form)
    {
        IsOverride = isOverride;
        _permission = permission;
        _requestName = requestName;
        ActionDescription = actionDescription;
        _dispatcher = dispatcher;
        _errors = errors;
        _currentUser = currentUser;
    }

    public bool IsOverride { get; }

    public LocalizedText ActionDescription { get; }

    public LocalizedText Instruction => LocalizedText.Of(IsOverride ? "Authorize.Override.Instruction" : "Authorize.StepUp.Instruction");

    [ObservableProperty]
    private string _approverUsername = string.Empty;

    [ObservableProperty]
    private SecretText? _password;

    [ObservableProperty]
    private LocalizedText? _error;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        Error = null;
        var approver = IsOverride ? ApproverUsername.Trim() : _currentUser.Username ?? string.Empty;
        if (approver.Length == 0 || Password is not { IsEmpty: false })
        {
            Error = LocalizedText.Of("Authorize.Required");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(new RequestOverrideCommand(_permission, _requestName, approver, Password));
            if (result.IsFailure)
            {
                Error = _errors.Present(result.Error).Inline ?? LocalizedText.Of("StepUp.Failed");
                return;
            }

            Close(result.Value.GrantId);
        }
        finally
        {
            IsBusy = false;
            Password = null;
        }
    }

    [RelayCommand]
    private void Dismiss() => Cancel();
}

/// <summary><see cref="IAuthorizationPrompt"/> over the dialog service.</summary>
public sealed class AuthorizationPrompt(IDialogService dialogs, IDispatcher dispatcher, IErrorPresenter errors, ICurrentUser currentUser)
    : IAuthorizationPrompt
{
    public Task<Guid?> RequestStepUpAsync(string permission, string requestName, LocalizedText actionDescription, CancellationToken ct = default)
        => dialogs.ShowAsync(new AuthorizationDialogViewModel(false, permission, requestName, actionDescription, dispatcher, errors, currentUser), ct);

    public Task<Guid?> RequestOverrideAsync(string permission, string requestName, LocalizedText actionDescription, CancellationToken ct = default)
        => dialogs.ShowAsync(new AuthorizationDialogViewModel(true, permission, requestName, actionDescription, dispatcher, errors, currentUser), ct);
}
