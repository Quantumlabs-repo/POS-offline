using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Clears another account's failed-attempt counter and lockout (SECURITY.md §5.4, §7.3): not oneself, Manager hierarchy
/// rule; rejected when the account has neither failed attempts nor a lockout. Audited <c>user.unlocked</c> with the
/// cleared counter. No step-up (§6.5); allowed in Restricted mode (D6).
/// </summary>
internal sealed class UnlockUserHandler(
    IUserRepository users,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<UnlockUserCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(UnlockUserCommand command, CancellationToken ct)
    {
        if (await users.GetAsync(command.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserManagementSupport.UserNotFound();
        }

        if (UserManagementSupport.CheckCanManageOther(currentUser, user) is { } error)
        {
            return error;
        }

        if (user.FailedLoginCount == 0 && user.LockedUntil is null)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.UserNotLockedOut);
        }

        var previousFailedCount = user.FailedLoginCount;
        user.ClearFailedLogins(clock.UtcNow);
        audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserUnlocked, user.Id, new(StringComparer.Ordinal)
        {
            ["failedLoginCount"] = previousFailedCount,
        }));
        return Result.Success(Unit.Value);
    }
}
