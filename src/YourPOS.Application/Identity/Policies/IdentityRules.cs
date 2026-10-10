using YourPOS.Application.Authorization;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity.Policies;

/// <summary>Role and account rules of SECURITY.md §7.3 shared by the Identity handlers.</summary>
public static class IdentityRules
{
    /// <summary>
    /// The effective permission snapshot of a role (D-A15): the Owner role always holds every catalog permission
    /// (§7.3, even if a link is missing in <c>role_permissions</c>); other roles hold exactly their stored codes that are
    /// in the catalog.
    /// </summary>
    public static IReadOnlySet<string> EffectivePermissions(Guid roleId, IEnumerable<string> storedCodes)
    {
        ArgumentNullException.ThrowIfNull(storedCodes);
        return roleId == SystemRoles.OwnerId
            ? PermissionCatalog.All.Select(definition => definition.Code).ToHashSet(StringComparer.Ordinal)
            : storedCodes.Where(PermissionCatalog.IsKnown).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Manager hierarchy rule (§7.3): an Owner manages every account; any other actor with <c>users.manage</c> manages
    /// only Cashier accounts.
    /// </summary>
    public static bool CanManageAccountWithRole(Guid? actorRoleId, Guid targetRoleId)
        => actorRoleId == SystemRoles.OwnerId || targetRoleId == SystemRoles.CashierId;

    /// <summary>Manager hierarchy rule (§7.3): only an Owner assigns a role other than Cashier.</summary>
    public static bool CanAssignRole(Guid? actorRoleId, Guid roleId)
        => actorRoleId == SystemRoles.OwnerId || roleId == SystemRoles.CashierId;

    /// <summary>Display names: 1–100 characters after trimming, no control characters.</summary>
    public static bool IsValidDisplayName(string? displayName)
        => TextRules.HasTrimmedLength(displayName, 1, User.DisplayNameMaxLength) && !displayName!.Any(char.IsControl);

    /// <summary><c>en</c>, <c>ar</c> or null (store default).</summary>
    public static bool IsValidPreferredLanguage(string? language) => language is null || UiLanguages.IsSupported(language);
}
