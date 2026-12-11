namespace YourPOS.Application.Abstractions.Audit;

/// <summary>
/// A language-neutral audit record (SECURITY.md §13; event codes <c>entity.past_tense_action</c>, DATABASE.md §3.10).
/// The actor, session, correlation id and timestamp are filled in by the implementation from ICurrentUser,
/// ICorrelationContext and IClock. <see cref="EntityId"/>, when present, is the entity's UUID. Metadata must never
/// contain secrets (the implementation also masks sensitive-looking keys).
/// </summary>
public sealed record AuditEntry(
    string EventType,
    string? EntityType,
    string? EntityId,
    IReadOnlyDictionary<string, object?> Metadata)
{
    /// <summary>
    /// <c>audit_logs.outcome</c> (SECURITY.md §13.2). When null the implementation derives it from the event type:
    /// <c>*.denied</c> → <see cref="AuditOutcome.Denied"/>, <c>*.failed</c> / <c>*_failed</c> →
    /// <see cref="AuditOutcome.Failure"/>, otherwise <see cref="AuditOutcome.Success"/>.
    /// </summary>
    public AuditOutcome? Outcome { get; init; }

    /// <summary>
    /// The manager-override / step-up approver (SECURITY.md §6.5). When null the implementation uses the override
    /// consumed by the current dispatch, if any.
    /// </summary>
    public Guid? ApproverUserId { get; init; }

    /// <summary>
    /// The actor (<c>audit_logs.user_id</c>) when it is not the current user: the user who just signed in
    /// (<c>user.logged_in</c>, written before the session begins), the previous user on a switch-user logout, the new
    /// Owner of first-run setup. When null the implementation uses <c>ICurrentUser</c>.
    /// </summary>
    public Guid? ActorUserId { get; init; }

    /// <summary>The login session id (<c>audit_logs.session_id</c>) to record with <see cref="ActorUserId"/>.</summary>
    public Guid? ActorSessionId { get; init; }
}

/// <summary><c>audit_logs.outcome</c>: stored as <c>SUCCESS</c> / <c>FAILURE</c> / <c>DENIED</c>.</summary>
public enum AuditOutcome
{
    Success,
    Failure,
    Denied,
}

/// <summary>Stages audit entries that commit together with the business transaction (ARCHITECTURE §9.2).</summary>
public interface IAuditTrail
{
    void Stage(AuditEntry entry);
}

/// <summary>
/// Writes an audit entry in its own short transaction, independent of any command transaction.
/// Used for <c>permission.denied</c>, whose command transaction never starts (ARCHITECTURE §9.2).
/// </summary>
public interface IIndependentAuditWriter
{
    Task WriteAsync(AuditEntry entry, CancellationToken ct);
}

/// <summary>The counters <see cref="ISecurityCounterWriter"/> can write (R4, SECURITY.md §5.4–§5.5).</summary>
public static class SecurityCounterKinds
{
    /// <summary>
    /// <c>users.failed_login_count</c>, <c>locked_until</c>, <c>last_failed_login_at</c> of <see cref="SecurityCounterWrite.SubjectId"/>
    /// (login, unlock-session and the approver of an override).
    /// </summary>
    public const string FailedLogin = "failed_login";

    /// <summary>The global <c>owner_recovery.failed_attempt_count</c> and <c>locked_until</c> (no subject id).</summary>
    public const string FailedRecovery = "failed_recovery";
}

/// <summary>
/// The new absolute counter state computed by the handler from the loaded row and the lockout policy (single
/// terminal: commands are sequential, so absolute values do not lose increments).
/// </summary>
public sealed record SecurityCounterValues(int FailedCount, DateTimeOffset? LockedUntil, DateTimeOffset LastFailedAt);

/// <summary>
/// A security-counter change plus its failure audit row(s) (R4). <see cref="Values"/> is null for an audit-only failure
/// (unknown username, attempt during an active lockout, disabled account): the counters are left unchanged.
/// <see cref="AdditionalAudit"/> carries e.g. <c>user.locked_out</c> when this failure starts a lockout.
/// </summary>
public sealed record SecurityCounterWrite(string CounterKind, Guid? SubjectId, AuditEntry FailureAudit)
{
    public SecurityCounterValues? Values { get; init; }

    public IReadOnlyList<AuditEntry> AdditionalAudit { get; init; } = [];
}

/// <summary>
/// Persists lockout counters and the failure audit row(s) in their own committed transaction (own connection), so a
/// [CommitsOnFailure] command can return a failure while the counter still commits (R4).
/// </summary>
public interface ISecurityCounterWriter
{
    Task WriteAsync(SecurityCounterWrite write, CancellationToken ct);
}
