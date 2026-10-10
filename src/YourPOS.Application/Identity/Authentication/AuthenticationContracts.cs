using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Identity.Authentication;

// Commands and queries of sign-in, session and recovery (ARCHITECTURE §3.8, SECURITY.md §5–§6). Names match
// LICENSING.md §6.2 (architecture test). Handlers live next to this file, one per request.

/// <summary>
/// Signs in (SECURITY.md §5.4, §6.1, §6.4). Anonymous; [CommitsOnFailure]: a failure commits the counters and the
/// <c>user.login_failed</c> (and <c>user.locked_out</c>) rows through ISecurityCounterWriter. A successful login while a
/// session is active is a switch user: the previous session ends (<c>user.logged_out</c> reason <c>switch_user</c>).
/// </summary>
[AllowAnonymous]
[CommitsOnFailure]
public sealed record LoginCommand(string Username, SecretText Password) : ICommand<LoginResult>;

/// <summary>The session that began. <see cref="EffectiveLanguage"/> = the user's preferred language or the store default.</summary>
public sealed record LoginResult(
    Guid SessionId,
    Guid UserId,
    string Username,
    string DisplayName,
    Guid RoleId,
    IReadOnlySet<string> Permissions,
    string EffectiveLanguage,
    bool MustChangePassword,
    int IdleLockMinutes);

/// <summary>Why a session ended (audit metadata <c>reason</c>). A switch user is recorded by LoginCommand.</summary>
public enum LogoutReason
{
    Explicit,
    Idle,
    Forced,
}

/// <summary>Ends the session (SECURITY.md §6.3), audited <c>user.logged_out</c>; drops every override grant.</summary>
[RequiresAuthenticatedUser]
[AllowedWhileLocked]
[AllowedBeforePasswordChange]
public sealed record LogoutCommand(LogoutReason Reason = LogoutReason.Explicit) : ICommand<Unit>;

/// <summary>Why a session was locked (audit metadata <c>reason</c>).</summary>
public enum SessionLockReason
{
    Manual,
    Idle,
    WindowsLock,
}

/// <summary>Locks the session (SECURITY.md §6.2), audited <c>session.locked</c>. Locking a locked session is a no-op.</summary>
[RequiresAuthenticatedUser]
[AllowedWhileLocked]
[AllowedBeforePasswordChange]
public sealed record LockSessionCommand(SessionLockReason Reason = SessionLockReason.Manual) : ICommand<Unit>;

/// <summary>
/// The same user re-enters their password to resume a locked session (SECURITY.md §6.2), audited
/// <c>session.unlocked</c>. [CommitsOnFailure]: failures count against the user's lockout counter (R4).
/// </summary>
[RequiresAuthenticatedUser]
[AllowedWhileLocked]
[AllowedBeforePasswordChange]
[CommitsOnFailure]
public sealed record UnlockSessionCommand(SecretText Password) : ICommand<Unit>;

/// <summary>
/// The signed-in user replaces their password (also the forced change after a temporary password), audited
/// <c>user.password_changed</c>; clears <c>must_change_password</c>.
/// </summary>
[RequiresAuthenticatedUser]
[AllowedBeforePasswordChange]
[CommitsOnFailure]
public sealed record ChangeOwnPasswordCommand(SecretText CurrentPassword, SecretText NewPassword) : ICommand<Unit>;

/// <summary>
/// Stores the signed-in user's preferred UI language (<c>en</c>, <c>ar</c>, or null = store default; ARCHITECTURE
/// §11.6). Not audited (U1). Returns the effective language.
/// </summary>
[RequiresAuthenticatedUser]
[AllowedBeforePasswordChange]
public sealed record ChangeOwnLanguageCommand(string? Language) : ICommand<string>;

/// <summary>
/// Issues a one-time grant (SECURITY.md §6.5): a manager override when <see cref="ApproverUsername"/> is another user
/// who holds <see cref="Permission"/> (override-eligible permissions only), or a step-up re-authentication when it is
/// the current user. <see cref="RequestName"/> is the type name of the command the grant is for (e.g.
/// <c>DisableUserCommand</c>). [CommitsOnFailure]: failures count against the APPROVER's lockout counter and write
/// <c>override.denied</c> (R4); success writes <c>override.granted</c>.
/// </summary>
[RequiresAuthenticatedUser]
[CommitsOnFailure]
public sealed record RequestOverrideCommand(string Permission, string RequestName, string ApproverUsername, SecretText ApproverPassword)
    : ICommand<OverrideGrantIssued>;

/// <summary>The grant to put on the re-submitted command (<see cref="IGrantBearer.GrantId"/>), valid until <see cref="ExpiresAt"/>.</summary>
public sealed record OverrideGrantIssued(Guid GrantId, OverrideGrantKind Kind, DateTimeOffset ExpiresAt);

/// <summary>
/// First-run setup (SECURITY.md §5.6, DEPLOYMENT.md §7 steps 2–3, DATABASE.md §10): under the first-run setup advisory
/// lock and only while no user exists, creates the Owner, the Owner recovery code and the store settings in one
/// transaction; audited <c>user.initial_owner_created</c>. Anonymous, allowed in every license mode. Does not sign in.
/// </summary>
[AllowAnonymous]
[Transactional]
public sealed record CreateInitialOwnerCommand(
    InitialBusinessSetup Setup,
    string Username,
    string DisplayName,
    SecretText Password,
    string? PreferredLanguage) : ICommand<InitialOwnerCreated>;

/// <summary>The new Owner and the recovery code to show ONCE (display form <c>XXXXX-XXXXX-XXXXX-XXXXX</c>).</summary>
public sealed record InitialOwnerCreated(Guid OwnerUserId, SecretText RecoveryCode);

/// <summary>
/// "Forgot Owner password" (SECURITY.md §5.5): the holder of the recovery code sets a new password for one active
/// Owner account. Anonymous; [CommitsOnFailure]: a wrong code commits the global recovery counter and
/// <c>recovery_code.use_failed</c> (R4). On success the code is consumed and a new one is returned (single use).
/// </summary>
[AllowAnonymous]
[CommitsOnFailure]
public sealed record RecoverOwnerPasswordCommand(string Username, SecretText RecoveryCode, SecretText NewPassword)
    : ICommand<OwnerPasswordRecovered>;

/// <summary>The replacement recovery code to show ONCE.</summary>
public sealed record OwnerPasswordRecovered(Guid OwnerUserId, SecretText NewRecoveryCode);

/// <summary>An Owner generates a new recovery code (§5.5), step-up required; audited <c>recovery_code.regenerated</c>.</summary>
[RequiresPermission(PermissionCodes.SettingsManage)]
[RequiresStepUp]
[Transactional]
public sealed record RegenerateRecoveryCodeCommand(Guid? GrantId = null) : ICommand<RecoveryCodeIssued>, IGrantBearer;

/// <summary>The new recovery code to show ONCE.</summary>
public sealed record RecoveryCodeIssued(SecretText RecoveryCode);

/// <summary>
/// What the app needs before anyone signs in (ARCHITECTURE §11.1 steps 6–7): whether first-run setup is required (no
/// users), the store's default UI language for the login screen, and the store name. Anonymous.
/// </summary>
[AllowAnonymous]
public sealed record GetSignInContextQuery : IQuery<SignInContext>;

public sealed record SignInContext(bool IsFirstRunSetupRequired, string DefaultUiLanguage, string StoreName);

/// <summary>The signed-in session (shell, lock screen). Admitted while locked and before a forced password change.</summary>
[RequiresAuthenticatedUser]
[AllowedWhileLocked]
[AllowedBeforePasswordChange]
public sealed record GetCurrentSessionQuery : IQuery<CurrentSessionInfo>;

public sealed record CurrentSessionInfo(
    Guid SessionId,
    Guid UserId,
    string Username,
    string DisplayName,
    Guid RoleId,
    IReadOnlySet<string> Permissions,
    DateTimeOffset AuthenticatedAtUtc,
    bool IsLocked,
    bool MustChangePassword,
    string? PreferredLanguage);
