namespace YourPOS.Application.Identity;

/// <summary>
/// The Identity audit event types (SECURITY.md §13.1, convention <c>&lt;entity&gt;.&lt;past_tense_action&gt;</c>). Each
/// needs an <c>Audit.{EventType}</c> resource key in both languages (the audit viewer renders codes, U1). Metadata never
/// contains passwords, hashes or recovery codes (SECURITY.md §13.2).
/// </summary>
public static class IdentityAuditEvents
{
    public const string UserLoggedIn = "user.logged_in";
    public const string UserLoginFailed = "user.login_failed";
    public const string UserLoggedOut = "user.logged_out";
    public const string SessionLocked = "session.locked";
    public const string SessionUnlocked = "session.unlocked";
    public const string UserLockedOut = "user.locked_out";
    public const string UserUnlocked = "user.unlocked";
    public const string UserPasswordChanged = "user.password_changed";
    public const string UserPasswordReset = "user.password_reset";
    public const string RecoveryCodeUsed = "recovery_code.used";
    public const string RecoveryCodeUseFailed = "recovery_code.use_failed";
    public const string RecoveryCodeRegenerated = "recovery_code.regenerated";
    public const string UserInitialOwnerCreated = "user.initial_owner_created";
    public const string UserCreated = "user.created";
    public const string UserUpdated = "user.updated";
    public const string UserDisabled = "user.disabled";
    public const string UserEnabled = "user.enabled";
    public const string UserRoleChanged = "user.role_changed";
    public const string RolePermissionsChanged = "role.permissions_changed";
    public const string OverrideGranted = "override.granted";
    public const string OverrideDenied = "override.denied";

    /// <summary>Written by AuthorizationBehavior (Phase 1).</summary>
    public const string PermissionDenied = "permission.denied";

    /// <summary>Every event type above (resource-coverage test, audit viewer).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        UserLoggedIn, UserLoginFailed, UserLoggedOut, SessionLocked, SessionUnlocked, UserLockedOut, UserUnlocked,
        UserPasswordChanged, UserPasswordReset, RecoveryCodeUsed, RecoveryCodeUseFailed, RecoveryCodeRegenerated,
        UserInitialOwnerCreated, UserCreated, UserUpdated, UserDisabled, UserEnabled, UserRoleChanged,
        RolePermissionsChanged, OverrideGranted, OverrideDenied, PermissionDenied,
    ];

    /// <summary>The <c>audit_logs.entity_type</c> used for user rows.</summary>
    public const string UserEntity = "User";

    /// <summary>The <c>audit_logs.entity_type</c> used for role rows.</summary>
    public const string RoleEntity = "Role";

    /// <summary>Metadata key/value vocabulary (language-neutral codes).</summary>
    public static class Reasons
    {
        public const string UnknownUser = "unknown_user";
        public const string InvalidPassword = "invalid_password";
        public const string LockedOut = "locked_out";
        public const string AccountDisabled = "account_disabled";
        public const string UnsupportedHashFormat = "unsupported_hash_format";
        public const string ApproverNotAuthorized = "approver_not_authorized";
        public const string NotOverrideEligible = "not_override_eligible";
        public const string InvalidCode = "invalid_code";
        public const string InvalidTarget = "invalid_target";
        public const string Explicit = "explicit";
        public const string SwitchUser = "switch_user";
        public const string Idle = "idle";
        public const string Forced = "forced";
        public const string Manual = "manual";
        public const string WindowsLock = "windows_lock";
    }
}
