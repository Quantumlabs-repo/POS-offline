using YourPOS.Domain.Common;

namespace YourPOS.Domain.Identity;

/// <summary>
/// A role and its permission set (DATABASE §3.8 <c>roles</c>, <c>role_permissions</c>). V1 has only the three seeded
/// system roles (<see cref="SystemRoles"/>): they are never renamed or deleted, and the Owner role's permissions
/// cannot be edited.
/// </summary>
public sealed class Role
{
    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<RolePermission> Permissions => _permissions;

    public bool IsOwner => Id == SystemRoles.OwnerId;

    /// <summary>Builds one of the seeded system roles (migration seed data and tests).</summary>
    public static Role CreateSystem(Guid id, string name, IEnumerable<string> permissionCodes, DateTimeOffset now)
    {
        if (!SystemRoles.IsSystemRole(id))
        {
            throw new ArgumentException("Not a system role id.", nameof(id));
        }

        Ensure.Utc(now);
        var role = new Role
        {
            Id = id,
            Name = Ensure.Text(name, 1, 100),
            IsSystem = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        role.SetPermissions(permissionCodes);
        return role;
    }

    public bool HasPermission(string permissionCode)
        => _permissions.Exists(permission => string.Equals(permission.PermissionCode, permissionCode, StringComparison.Ordinal));

    /// <summary>Replaces the permission set (<c>UpdateRolePermissionsCommand</c>); rejected for the Owner role.</summary>
    public DomainResult ReplacePermissions(IEnumerable<string> permissionCodes, DateTimeOffset now)
    {
        Ensure.Utc(now);
        if (IsOwner)
        {
            return DomainResult.Failure(IdentityErrors.OwnerRolePermissionsImmutable);
        }

        SetPermissions(permissionCodes);
        UpdatedAt = now;
        return DomainResult.Success();
    }

    private void SetPermissions(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        var codes = permissionCodes.Distinct(StringComparer.Ordinal).ToList();
        if (codes.Find(code => !Permission.IsValidCode(code)) is { } invalid)
        {
            throw new ArgumentException($"Invalid permission code '{invalid}'.", nameof(permissionCodes));
        }

        _permissions.RemoveAll(existing => !codes.Contains(existing.PermissionCode, StringComparer.Ordinal));
        foreach (var code in codes.Where(code => !HasPermission(code)))
        {
            _permissions.Add(new RolePermission(Id, code));
        }
    }
}
