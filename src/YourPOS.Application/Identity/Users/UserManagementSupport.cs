using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Users;

/// <summary>Rules and error factories shared by the user-management handlers (SECURITY.md §7.3).</summary>
internal static class UserManagementSupport
{
    public static Error UserNotFound() => Error.Create(ErrorCategory.NotFound, IdentityErrorCodes.UserNotFound);

    public static Error RoleNotFound() => Error.Create(ErrorCategory.NotFound, IdentityErrorCodes.RoleNotFound);

    public static Error BusinessRule(string code) => Error.Create(ErrorCategory.BusinessRule, code);

    /// <summary>
    /// The checks every administrative action on another account shares: not one's own account
    /// (<see cref="IdentityErrorCodes.CannotManageSelf"/>) and the Manager hierarchy rule
    /// (<see cref="IdentityErrorCodes.HierarchyViolation"/>). Null when the actor may manage <paramref name="target"/>.
    /// </summary>
    public static Error? CheckCanManageOther(ICurrentUser actor, User target)
    {
        if (actor.UserId == target.Id)
        {
            return BusinessRule(IdentityErrorCodes.CannotManageSelf);
        }

        return IdentityRules.CanManageAccountWithRole(actor.RoleId, target.RoleId)
            ? null
            : BusinessRule(IdentityErrorCodes.HierarchyViolation);
    }

    /// <summary>
    /// Applies the password policy to an admin-chosen temporary password (target username and store name as context);
    /// a Validation error on <paramref name="field"/> when it is not acceptable.
    /// </summary>
    public static async Task<Error?> CheckTemporaryPasswordAsync(
        SecretText password, string username, string field, IBusinessSettingsStore settings, CancellationToken ct)
    {
        var store = await settings.GetStoreAsync(ct).ConfigureAwait(false);
        var violations = PasswordPolicy.Check(password.Reveal(), username, store.Name);
        return violations.Count == 0
            ? null
            : Error.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [.. violations] });
    }

    /// <summary>An audit entry about the user <paramref name="userId"/> (entity <c>User</c>).</summary>
    public static AuditEntry UserAudit(string eventType, Guid userId, Dictionary<string, object?>? metadata = null)
        => new(eventType, IdentityAuditEvents.UserEntity, userId.ToString(), metadata ?? new Dictionary<string, object?>(StringComparer.Ordinal));
}
