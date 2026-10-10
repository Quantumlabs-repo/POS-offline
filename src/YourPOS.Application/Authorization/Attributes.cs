namespace YourPOS.Application.Authorization;

// Every command and query carries exactly ONE of the first three attributes (ARCHITECTURE §9.2; architecture test).

/// <summary>Requires the current user to hold <paramref name="permission"/> (SECURITY.md §7.2 codes).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresPermissionAttribute(string permission) : Attribute
{
    public string Permission { get; } = permission;
}

/// <summary>Requires any signed-in user (for example ChangeOwnPasswordCommand, ClearCartCommand).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresAuthenticatedUserAttribute : Attribute;

/// <summary>No user required (LoginCommand, CreateInitialOwnerCommand, GetLicenseStatusQuery, ...).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowAnonymousAttribute : Attribute;

/// <summary>
/// The command may run under <c>SystemPrincipal</c> (R5). Only valid together with <see cref="RequiresPermissionAttribute"/>;
/// in V1 only <c>CreateBackupCommand</c> carries it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SystemOperationAttribute : Attribute;

/// <summary>
/// Security counters and the failure audit row written through <c>ISecurityCounterWriter</c> commit even when the
/// command fails (R4). Only on LoginCommand, UnlockSessionCommand, RequestOverrideCommand, RecoverOwnerPasswordCommand.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class CommitsOnFailureAttribute : Attribute;

/// <summary>
/// The command's handler runs inside a database transaction (TransactionBehavior). Every command that changes
/// financial or stock data must carry it (architecture test).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class TransactionalAttribute : Attribute;

/// <summary>
/// High-impact action (SECURITY.md §6.5 step-up table): even a user who holds the <see cref="RequiresPermissionAttribute"/>
/// permission must re-enter their own password first. The UI obtains a step-up grant with <c>RequestOverrideCommand</c>
/// (approver = the current user) and re-submits the command with its <see cref="IGrantBearer.GrantId"/>. Only valid on
/// a command that declares <see cref="RequiresPermissionAttribute"/> and implements <see cref="IGrantBearer"/>
/// (architecture test).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresStepUpAttribute : Attribute;

/// <summary>
/// Admitted while the user session is locked (SECURITY.md §6.2): UnlockSessionCommand, LogoutCommand,
/// LockSessionCommand, GetCurrentSessionQuery. Every other non-anonymous request is refused with
/// <c>Auth.SessionLocked</c> until the session is unlocked.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowedWhileLockedAttribute : Attribute;

/// <summary>
/// Admitted while the signed-in user must still replace a temporary password (SECURITY.md §5.3, §7.3):
/// ChangeOwnPasswordCommand, LogoutCommand, LockSessionCommand, UnlockSessionCommand, ChangeOwnLanguageCommand,
/// GetCurrentSessionQuery. Every other non-anonymous request is refused with <c>Auth.PasswordChangeRequired</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowedBeforePasswordChangeAttribute : Attribute;

/// <summary>
/// A command that can be admitted by a manager-override or step-up grant (SECURITY.md §6.5 step 4): the UI re-submits
/// it carrying the <see cref="GrantId"/> returned by <c>RequestOverrideCommand</c>. Required on every command with
/// <see cref="RequiresStepUpAttribute"/> and on every command whose permission is override-eligible (architecture test).
/// </summary>
public interface IGrantBearer
{
    /// <summary>The grant to consume, or null on the first submission.</summary>
    Guid? GrantId { get; }
}
