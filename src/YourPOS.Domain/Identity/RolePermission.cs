namespace YourPOS.Domain.Identity;

/// <summary>A role's grant of one permission (DATABASE §3.8 <c>role_permissions</c>, key <c>(role_id, permission_code)</c>).</summary>
public sealed class RolePermission
{
    private RolePermission()
    {
    }

    internal RolePermission(Guid roleId, string permissionCode)
    {
        RoleId = roleId;
        PermissionCode = permissionCode;
    }

    public Guid RoleId { get; private set; }

    public string PermissionCode { get; private set; } = string.Empty;
}
