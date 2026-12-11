using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Updates display name, preferred language and role (SECURITY.md §7.3, D-A12). A user may edit their own display name
/// and language but never their own role; another account must be manageable by the actor (Manager hierarchy rule) and
/// a new role assignable by the actor; the last active Owner cannot be demoted. Nothing changed → no audit. Audited
/// <c>user.updated</c> {changed} and <c>user.role_changed</c> {oldRoleId, newRoleId}.
/// </summary>
internal sealed class UpdateUserHandler(
    IUserRepository users,
    IRoleRepository roles,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<UpdateUserCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(UpdateUserCommand command, CancellationToken ct)
    {
        if (await users.GetAsync(command.UserId, ct).ConfigureAwait(false) is not { } user)
        {
            return UserManagementSupport.UserNotFound();
        }

        var isSelf = currentUser.UserId == user.Id;
        var roleChanged = user.RoleId != command.RoleId;
        if (roleChanged && await CheckRoleChangeAsync(user, command.RoleId, isSelf, ct).ConfigureAwait(false) is { } roleError)
        {
            return roleError;
        }

        if (!isSelf && !IdentityRules.CanManageAccountWithRole(currentUser.RoleId, user.RoleId))
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.HierarchyViolation);
        }

        var now = clock.UtcNow;
        var displayName = command.DisplayName.Trim();
        var changed = new List<string>();
        if (!string.Equals(user.DisplayName, displayName, StringComparison.Ordinal))
        {
            user.ChangeDisplayName(displayName, now);
            changed.Add("displayName");
        }

        if (!string.Equals(user.PreferredLanguage, command.PreferredLanguage, StringComparison.Ordinal))
        {
            user.ChangePreferredLanguage(command.PreferredLanguage, now);
            changed.Add("preferredLanguage");
        }

        if (changed.Count > 0)
        {
            audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserUpdated, user.Id, new(StringComparer.Ordinal)
            {
                ["changed"] = changed.ToArray(),
            }));
        }

        if (roleChanged)
        {
            var oldRoleId = user.RoleId;
            user.ChangeRole(command.RoleId, now);
            audit.Stage(UserManagementSupport.UserAudit(IdentityAuditEvents.UserRoleChanged, user.Id, new(StringComparer.Ordinal)
            {
                ["oldRoleId"] = oldRoleId,
                ["newRoleId"] = command.RoleId,
            }));
        }

        return Result.Success(Unit.Value);
    }

    private async Task<Error?> CheckRoleChangeAsync(User user, Guid newRoleId, bool isSelf, CancellationToken ct)
    {
        if (isSelf)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.CannotManageSelf);
        }

        if (await roles.GetAsync(newRoleId, ct).ConfigureAwait(false) is null)
        {
            return UserManagementSupport.RoleNotFound();
        }

        if (!IdentityRules.CanManageAccountWithRole(currentUser.RoleId, user.RoleId)
            || !IdentityRules.CanAssignRole(currentUser.RoleId, newRoleId))
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.HierarchyViolation);
        }

        var demotesActiveOwner = user.IsActive && user.RoleId == SystemRoles.OwnerId && newRoleId != SystemRoles.OwnerId;
        return demotesActiveOwner && await users.CountActiveOwnersAsync(user.Id, ct).ConfigureAwait(false) == 0
            ? UserManagementSupport.BusinessRule(IdentityErrorCodes.LastActiveOwner)
            : null;
    }
}
