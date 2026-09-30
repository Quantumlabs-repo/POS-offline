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
