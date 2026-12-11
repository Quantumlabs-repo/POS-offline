using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>What the login screen needs before anyone signs in (ARCHITECTURE §11.1 steps 6–7, D-A11).</summary>
internal sealed class GetSignInContextHandler(IUserRepository users, IBusinessSettingsStore settings)
    : IQueryHandler<GetSignInContextQuery, SignInContext>
{
    public async Task<Result<SignInContext>> HandleAsync(GetSignInContextQuery query, CancellationToken ct)
    {
        var anyUser = await users.AnyAsync(ct).ConfigureAwait(false);
        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        return Result.Success(new SignInContext(!anyUser, store.DefaultUiLanguage, store.Name));
    }
}
