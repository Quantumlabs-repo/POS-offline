using YourPOS.Domain.Identity;

namespace YourPOS.Application.Identity;

/// <summary>
/// Error codes of the Identity module (Phase 4). Each needs an <c>Error.{Code}</c> resource key in both
/// <c>Strings.resx</c> and <c>Strings.ar.resx</c> (localization coverage gate). Field-level validation codes are listed
/// here too (ErrorPresenter maps field codes to <c>Error.{code}</c> as well).
/// </summary>
public static class IdentityErrorCodes
{
    // --- Authentication -------------------------------------------------------------------------------------------

    /// <summary>"Username or password is incorrect" — unknown user, wrong password, unsupported hash (SECURITY.md §5.4).</summary>
    public const string InvalidCredentials = "Identity.InvalidCredentials";

    /// <summary>The account is temporarily locked after failed attempts; Args: <c>LockedUntil</c> (UTC).</summary>
    public const string AccountLocked = "Identity.AccountLocked";

    /// <summary>The account is disabled by an administrator (reported only after a correct password).</summary>
    public const string AccountDisabled = "Identity.AccountDisabled";

    /// <summary>UnlockSessionCommand while the session is not locked.</summary>
    public const string SessionNotLocked = "Identity.SessionNotLocked";

    /// <summary>ChangeOwnPasswordCommand: the current password is wrong.</summary>
    public const string CurrentPasswordIncorrect = "Identity.CurrentPasswordIncorrect";

    // --- First run and recovery -----------------------------------------------------------------------------------

    /// <summary>CreateInitialOwnerCommand after a user already exists (T15).</summary>
    public const string SetupAlreadyCompleted = "Identity.SetupAlreadyCompleted";

    /// <summary>RecoverOwnerPasswordCommand: wrong or malformed recovery code.</summary>
    public const string RecoveryCodeInvalid = "Identity.RecoveryCodeInvalid";

    /// <summary>The recovery flow is temporarily locked after failed attempts; Args: <c>LockedUntil</c> (UTC).</summary>
    public const string RecoveryLocked = "Identity.RecoveryLocked";

    /// <summary>The recovery code is valid but the username is not an active Owner (the code is not consumed).</summary>
    public const string RecoveryTargetInvalid = "Identity.RecoveryTargetInvalid";

    /// <summary>No recovery code exists yet (before first-run setup).</summary>
    public const string RecoveryNotConfigured = "Identity.RecoveryNotConfigured";

    // --- Override / step-up ---------------------------------------------------------------------------------------

    /// <summary>The approver's username or password is incorrect (also unknown approver).</summary>
    public const string OverrideInvalidCredentials = "Identity.OverrideInvalidCredentials";

    /// <summary>The approver is active and authenticated but does not hold the permission.</summary>
    public const string OverrideApproverNotAuthorized = "Identity.OverrideApproverNotAuthorized";

    /// <summary>A manager override was asked for a permission that is not override-eligible (SECURITY.md §7.2 "O").</summary>
    public const string OverrideNotAllowed = "Identity.OverrideNotAllowed";

    // --- User management ------------------------------------------------------------------------------------------

    public const string UserNotFound = "Identity.UserNotFound";

    public const string RoleNotFound = "Identity.RoleNotFound";

    /// <summary>Disabling, unlocking or resetting the password of one's own account, or changing one's own role (§7.3).</summary>
    public const string CannotManageSelf = "Identity.CannotManageSelf";

    /// <summary>Manager hierarchy rule (§7.3): a non-Owner may manage only Cashier accounts and assign only the Cashier role.</summary>
    public const string HierarchyViolation = "Identity.HierarchyViolation";

    public const string UserAlreadyDisabled = "Identity.UserAlreadyDisabled";

    public const string UserAlreadyEnabled = "Identity.UserAlreadyEnabled";

    /// <summary>UnlockUserCommand on an account that is neither locked nor has failed attempts.</summary>
    public const string UserNotLockedOut = "Identity.UserNotLockedOut";

    /// <summary>At least one active Owner must remain (shared with the database trigger translation).</summary>
    public const string LastActiveOwner = "Identity.LastActiveOwner";

    /// <summary>Case-insensitive duplicate username (shared with the unique-index translation).</summary>
    public const string DuplicateUsername = "Identity.DuplicateUsername";

    /// <summary>UpdateRolePermissionsCommand: a code that is not in the permission catalog.</summary>
    public const string UnknownPermission = "Identity.UnknownPermission";

    /// <summary>UpdateRolePermissionsCommand: an Owner-reserved permission granted to another role (§7.3).</summary>
    public const string OwnerReservedPermission = "Identity.OwnerReservedPermission";

    /// <summary>The Owner role's permissions cannot be edited (Domain).</summary>
    public const string OwnerRolePermissionsImmutable = IdentityErrors.OwnerRolePermissionsImmutable;

    // --- Field validation codes -----------------------------------------------------------------------------------

    /// <summary>Username: 3–32 characters, no control characters (Domain).</summary>
    public const string InvalidUsername = IdentityErrors.InvalidUsername;

    /// <summary>Display name: 1–100 characters after trimming, no control characters.</summary>
    public const string InvalidDisplayName = "Identity.InvalidDisplayName";

    /// <summary>Preferred / default / receipt language must be <c>en</c> or <c>ar</c>.</summary>
    public const string UnsupportedLanguage = "Identity.UnsupportedLanguage";

    public const string PasswordTooShort = "Identity.PasswordTooShort";

    public const string PasswordTooLong = "Identity.PasswordTooLong";

    /// <summary>On the embedded common-password blocklist (SECURITY.md §5.3).</summary>
    public const string PasswordTooCommon = "Identity.PasswordTooCommon";

    public const string PasswordContainsUsername = "Identity.PasswordContainsUsername";

    public const string PasswordContainsStoreName = "Identity.PasswordContainsStoreName";

    /// <summary>Contains the product name "yourpos".</summary>
    public const string PasswordContainsProductName = "Identity.PasswordContainsProductName";

    /// <summary>The new password equals the current one.</summary>
    public const string PasswordSameAsCurrent = "Identity.PasswordSameAsCurrent";

    /// <summary>An unknown permission code or request name in RequestOverrideCommand.</summary>
    public const string InvalidOverrideRequest = "Identity.InvalidOverrideRequest";

    /// <summary>Store setup: an invalid store name, address, phone, time zone, currency or receipt language value.</summary>
    public const string InvalidStoreSetup = "Identity.InvalidStoreSetup";
}
