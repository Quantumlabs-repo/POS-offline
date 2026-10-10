using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Startup;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Full-window gate shown after a sign-in with a temporary password (SECURITY.md §5.3, §7.3): the account can do nothing
/// else until the password is changed. Result true = changed, false = the user signed out instead.
/// </summary>
public sealed partial class ForcedPasswordChangeViewModel : GateViewModel<bool>
{
    private readonly IDispatcher _dispatcher;

    public ForcedPasswordChangeViewModel(IDispatcher dispatcher, IErrorPresenter errors, string displayName)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(errors);
        _dispatcher = dispatcher;
        Form = new PasswordChangeForm(dispatcher, errors);
        DisplayName = displayName;
    }

    public PasswordChangeForm Form { get; }

    /// <summary>The signed-in user's display name (user data).</summary>
    public string DisplayName { get; }

    [RelayCommand]
    private async Task ChangeAsync()
    {
        if (await Form.SubmitAsync())
        {
            Complete(true);
        }
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        await _dispatcher.SendAsync(new LogoutCommand(), CancellationToken.None);
        Complete(false);
    }
}
