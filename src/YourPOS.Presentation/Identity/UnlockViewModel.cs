using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>How the lock screen ended.</summary>
public enum UnlockOutcome
{
    Unlocked,
    SwitchUser,
}

/// <summary>
/// The lock screen (SECURITY.md §6.2): the same user re-enters their password. The page behind it stays alive (a sale in
/// progress is untouched); failures count against the account's lockout. "Sign in as someone else" ends the session.
/// </summary>
public sealed partial class UnlockViewModel : GateViewModel<UnlockOutcome>
{
    private readonly IDispatcher _dispatcher;
    private readonly IErrorPresenter _errors;

    public UnlockViewModel(IDispatcher dispatcher, IErrorPresenter errors, ICurrentUser currentUser, string displayName)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(currentUser);
        _dispatcher = dispatcher;
        _errors = errors;
        Username = currentUser.Username ?? string.Empty;
        DisplayName = displayName;
    }

    public string Username { get; }

    /// <summary>The signed-in user's display name (user data).</summary>
    public string DisplayName { get; }

    [ObservableProperty]
    private SecretText? _password;

    [ObservableProperty]
    private LocalizedText? _error;

    [ObservableProperty]
    private bool _isBusy;

    [RelayCommand]
    private async Task UnlockAsync()
    {
        Error = null;
        if (Password is not { IsEmpty: false })
        {
            Error = LocalizedText.Of("Unlock.Error.Required");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _dispatcher.SendAsync(new UnlockSessionCommand(Password));
            if (result.IsFailure)
            {
                Error = _errors.Present(result.Error).Inline ?? LocalizedText.Of("Unlock.Error.Required");
                return;
            }

            Complete(UnlockOutcome.Unlocked);
        }
        finally
        {
            IsBusy = false;
            Password = null;
        }
    }

    [RelayCommand]
    private void SwitchUser() => Complete(UnlockOutcome.SwitchUser);
}
