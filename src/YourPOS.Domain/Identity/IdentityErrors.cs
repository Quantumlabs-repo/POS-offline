namespace YourPOS.Domain.Identity;

/// <summary>Identity error codes.</summary>
public static class IdentityErrors
{
    public const string InvalidUsername = "Identity.InvalidUsername";
    /// <summary>The Owner role always holds every permission and cannot be edited (SECURITY §7.3).</summary>
    public const string OwnerRolePermissionsImmutable = "Identity.OwnerRolePermissionsImmutable";
}
