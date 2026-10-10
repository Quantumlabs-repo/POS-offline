using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Disables another account (never deleted; SECURITY.md §7.3): not oneself, Manager hierarchy rule, not already
/// disabled, not the last active Owner. Audited <c>user.disabled</c>. Allowed in Restricted mode (D6).
/// </summary>
internal sealed class DisableUserHandler(
    IUserRepository users,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<DisableUserCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DisableUserCommand command, CancellationToken ct)
    {
        if (await users.GetAsync(command.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserManagementSupport.UserNotFound();
        }

        if (UserManagementSupport.CheckCanManageOther(currentUser, user) is { } error)
        {
            return error;
        }

        if (!user.IsActive)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.UserAlreadyDisabled);
        }

        if (user.RoleId == SystemRoles.OwnerId && await users.CountActiveOwnersAsync(user.Id, ct).ConfigureAwait(false) == 0)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.LastActiveOwner);
        }

        user.Deactivate(clock.UtcNow);
        audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserDisabled, user.Id));
        return Result.Success(Unit.Value);
    }
}
