using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Identity.Authentication.AuthenticationSupport;

namespace YourPOS.Application.Identity.Authentication;

/// <summary>
/// First-run setup (SECURITY.md §5.6, DEPLOYMENT.md §7 steps 2–3, D-A9; [Transactional]): takes the first-run setup
/// advisory lock FIRST, rejects when any user exists (T15), then creates the Owner, the Owner recovery code (hash only)
/// and the store/currency/receipt-language settings in the command transaction; audited
/// <c>user.initial_owner_created</c> with the new Owner as actor. Does not sign in.
/// </summary>
internal sealed class CreateInitialOwnerHandler(
    IFirstRunSetupLock setupLock,
    IUserRepository users,
    IOwnerRecoveryStore recovery,
    IBusinessSettingsStore settings,
    IPasswordHasher hasher,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<CreateInitialOwnerCommand, InitialOwnerCreated>
{
    public async Task<Result<InitialOwnerCreated>> HandleAsync(CreateInitialOwnerCommand command, CancellationToken ct)
    {
        await setupLock.AcquireAsync(ct).ConfigureAwait(false);
        if (await users.AnyAsync(ct).ConfigureAwait(false))
        {
            return BusinessRule(IdentityErrorCodes.SetupAlreadyCompleted);
        }

        var username = Username.Parse(command.Username);
        var store = Trimmed(command.Setup.Store);
        var violations = PasswordPolicy.Check(command.Password.Reveal(), username.Value, store.Name);
        if (violations.Count != 0)
        {
            return FieldError(nameof(CreateInitialOwnerCommand.Password), violations);
        }

        var now = clock.UtcNow;
        var passwordHash = await hasher.HashAsync(PasswordPolicy.Normalize(command.Password.Reveal()), ct).ConfigureAwait(false);
        var owner = User.Create(username, command.DisplayName.Trim(), passwordHash, SystemRoles.OwnerId, command.PreferredLanguage, now);
        users.Add(owner);

        var code = OwnerRecoveryCode.Generate();
        var codeHash = await hasher.HashAsync(OwnerRecoveryCode.Normalize(code)!, ct).ConfigureAwait(false);
        await recovery.SetCodeAsync(codeHash, now, ct).ConfigureAwait(false);

        await settings.StageInitialSetupAsync(command.Setup with { Store = store }, owner.Id, now, ct).ConfigureAwait(false);

        audit.Stage(UserAudit(IdentityAuditEvents.UserInitialOwnerCreated, owner.Id, Metadata(("username", owner.Username.Value), ("roleId", owner.RoleId)))
            with { ActorUserId = owner.Id });

        return Result.Success(new InitialOwnerCreated(owner.Id, new SecretText(code)));
    }

    private static StoreSettings Trimmed(StoreSettings store)
        => store with { Name = store.Name.Trim(), Address = store.Address?.Trim() ?? string.Empty, Phone = store.Phone?.Trim() ?? string.Empty };
}
