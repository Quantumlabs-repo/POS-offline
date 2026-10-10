using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Identity.Users;

/// <summary>
/// Replaces the permission set of the Manager or Cashier role (SECURITY.md §7.3): the Owner role is immutable and
/// Owner-reserved permissions can never be granted to another role (unknown codes are rejected by the validator).
/// An unchanged set is a no-op (no audit). Audited <c>role.permissions_changed</c> {roleId, added, removed} (sorted).
/// </summary>
internal sealed class UpdateRolePermissionsHandler(
    IRoleRepository roles,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<UpdateRolePermissionsCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(UpdateRolePermissionsCommand command, CancellationToken ct)
    {
        if (await roles.GetAsync(command.RoleId, ct).ConfigureAwait(false) is not { } role)
        {
            return UserManagementSupport.RoleNotFound();
        }

        if (role.IsOwner)
        {
            return UserManagementSupport.BusinessRule(IdentityErrorCodes.OwnerRolePermissionsImmutable);
        }

        var requested = command.Permissions.ToHashSet(StringComparer.Ordinal);
        if (requested.Where(code => PermissionCatalog.Find(code)?.IsOwnerReserved == true).Order(StringComparer.Ordinal).FirstOrDefault()
            is { } reserved)
        {
            return Error.Create(ErrorCategory.BusinessRule, IdentityErrorCodes.OwnerReservedPermission,
                new Dictionary<string, object>(StringComparer.Ordinal) { ["Permission"] = reserved });
        }

        var current = role.Permissions.Select(link => link.PermissionCode).ToHashSet(StringComparer.Ordinal);
        string[] added = [.. requested.Except(current).Order(StringComparer.Ordinal)];
        string[] removed = [.. current.Except(requested).Order(StringComparer.Ordinal)];
        if (added.Length == 0 && removed.Length == 0)
        {
            return Result.Success(Unit.Value);
        }

        var replaced = role.ReplacePermissions(requested, clock.UtcNow);
        if (replaced.IsFailure)
        {
            return UserManagementSupport.BusinessRule(replaced.Error.Code);
        }

        audit.Stage(new AuditEntry(IdentityAuditEvents.RolePermissionsChanged, IdentityAuditEvents.RoleEntity, role.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["roleId"] = role.Id,
                ["added"] = added,
                ["removed"] = removed,
            }));
        return Result.Success(Unit.Value);
    }
}
