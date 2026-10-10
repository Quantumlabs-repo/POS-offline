using YourPOS.Application.Abstractions;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Identity;

/// <summary>
/// Saves the language chosen from the user menu as the signed-in user's preferred language (ChangeOwnLanguageCommand,
/// U1). Before sign-in (login screen, first-run wizard) the choice only changes the UI and nothing is stored.
/// </summary>
public sealed class UserLanguagePreferenceStore(IDispatcher dispatcher, ICurrentUser currentUser) : ILanguagePreferenceStore
{
    public async Task SaveAsync(string language, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
        {
            return;
        }

        var result = await dispatcher.SendAsync(new ChangeOwnLanguageCommand(language), ct);
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The language preference was not saved ({result.Error.Code}).");
        }
    }
}
