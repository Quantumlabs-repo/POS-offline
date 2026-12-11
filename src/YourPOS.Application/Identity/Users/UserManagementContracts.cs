using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Identity.Users;

// User and role management (ARCHITECTURE §3.8, SECURITY.md §7.3). Names and Restricted-mode classification match
// LICENSING.md §6.2. Manager hierarchy rule: a non-Owner manages only Cashier accounts and assigns only the Cashier
// role. Step-up per SECURITY.md §6.5 (create/disable/enable/role change/reset another user's password; role permission
// sets); UnlockUserCommand needs no step-up.

/// <summary>Creates a user with an admin-chosen temporary password (must change at first login); audited <c>user.created</c>.</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
[Transactional]
public sealed record CreateUserCommand(
    string Username,
    string DisplayName,
    Guid RoleId,
    SecretText TemporaryPassword,
    string? PreferredLanguage,
    Guid? GrantId = null) : ICommand<Guid>, IGrantBearer;

/// <summary>
/// Updates display name, role and preferred language; audited <c>user.updated</c> (changed fields) and
/// <c>user.role_changed</c> (old/new role). A user cannot change their own role; the last active Owner cannot be demoted.
/// Always step-up (it can change the role). Blocked in Restricted/Invalid (D6).
/// </summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
[Transactional]
public sealed record UpdateUserCommand(
    Guid UserId,
    string DisplayName,
    Guid RoleId,
    string? PreferredLanguage,
    Guid? GrantId = null) : ICommand<Unit>, IGrantBearer;

/// <summary>Disables an account (never deleted); not oneself, not the last active Owner; audited <c>user.disabled</c>.</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
[Transactional]
public sealed record DisableUserCommand(Guid UserId, Guid? GrantId = null) : ICommand<Unit>, IGrantBearer;

/// <summary>Re-enables a disabled account; audited <c>user.enabled</c>. Blocked in Restricted/Invalid (D6).</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
[Transactional]
public sealed record EnableUserCommand(Guid UserId, Guid? GrantId = null) : ICommand<Unit>, IGrantBearer;

/// <summary>
/// Sets an admin-chosen temporary password on another user's account (must change at next login) and clears its
/// lockout; audited <c>user.password_reset</c>. Not for one's own account (use ChangeOwnPasswordCommand).
/// </summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
[Transactional]
public sealed record ResetUserPasswordCommand(Guid UserId, SecretText TemporaryPassword, Guid? GrantId = null)
    : ICommand<Unit>, IGrantBearer;

/// <summary>Clears another user's failed-attempt counter and lockout (SECURITY.md §5.4); audited <c>user.unlocked</c>.</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[Transactional]
public sealed record UnlockUserCommand(Guid UserId) : ICommand<Unit>;

/// <summary>
/// Replaces the permission set of the Manager or Cashier role (Owner only, step-up; SECURITY.md §7.3): the Owner role
/// is immutable and Owner-reserved permissions can never be granted to another role. Takes effect at the next login of
/// the role's users. Audited <c>role.permissions_changed</c> with the added and removed codes.
/// </summary>
[RequiresPermission(PermissionCodes.RolesManage)]
[RequiresStepUp]
[Transactional]
public sealed record UpdateRolePermissionsCommand(Guid RoleId, IReadOnlyList<string> Permissions, Guid? GrantId = null)
    : ICommand<Unit>, IGrantBearer;

/// <summary>The user list for user management.</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
public sealed record ListUsersQuery(bool IncludeInactive = true) : IQuery<IReadOnlyList<UserSummary>>;

/// <summary>One user for the edit form; NotFound when unknown.</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
public sealed record GetUserQuery(Guid UserId) : IQuery<UserSummary>;

/// <summary>The roles with their permission codes (user form role picker, role editor).</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
public sealed record ListRolesQuery : IQuery<IReadOnlyList<RoleSummary>>;
