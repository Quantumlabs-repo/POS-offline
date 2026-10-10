using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// Stores the signed-in user's preferred UI language (ARCHITECTURE §11.6; null = store default). Not audited (U1).
/// Saved first, then the session's language is updated (D-A1). Returns the effective language.
/// </summary>
internal sealed class ChangeOwnLanguageHandler(
    IUserRepository users,
    IBusinessSettingsStore settings,
    IUnitOfWork unitOfWork,
    UserSessionContext session,
    IClock clock) : ICommandHandler<ChangeOwnLanguageCommand, string>
{
    public async Task<Result<string>> HandleAsync(ChangeOwnLanguageCommand command, CancellationToken ct)
    {
        if (session.Session is not { } current)
        {
            return Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);
        }

        if (await users.GetAsync(current.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserNotFound();
        }

        if (!string.Equals(user.PreferredLanguage, command.Language, StringComparison.Ordinal))
        {
            user.ChangePreferredLanguage(command.Language, clock.UtcNow);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        session.SetPreferredLanguage(command.Language);
        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        return Result.Success(command.Language ?? store.DefaultUiLanguage);
    }
}
