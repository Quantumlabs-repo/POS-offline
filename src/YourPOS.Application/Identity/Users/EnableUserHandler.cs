using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Re-enables a disabled account (SECURITY.md §7.3): not oneself, Manager hierarchy rule, not already enabled.
/// Audited <c>user.enabled</c>. Blocked in Restricted mode (D6, by the license gate).
/// </summary>
internal sealed class EnableUserHandler(
    IUserRepository users,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<EnableUserCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(EnableUserCommand command, CancellationToken ct)
    {
        if (await users.GetAsync(command.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserManagementSupport.UserNotFound();
        }

        if (UserManagementSupport.CheckCanManageOther(currentUser, user) is { } error)
        {
            return error;
        }

        if (user.IsActive)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.UserAlreadyEnabled);
        }

        user.Activate(clock.UtcNow);
        audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserEnabled, user.Id));
        return Result.Success(Unit.Value);
    }
}
