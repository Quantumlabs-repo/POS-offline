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

/// <summary>A security-counter change plus its failure audit row (R4).</summary>
public sealed record SecurityCounterWrite(string CounterKind, Guid? SubjectId, AuditEntry FailureAudit);

/// <summary>
/// Persists lockout counters and the failure audit row in their own committed transaction, so a
/// [CommitsOnFailure] command can return a failure while the counter still commits (R4). Phase 4 fills the counters.
/// </summary>
public interface ISecurityCounterWriter
{
    Task WriteAsync(SecurityCounterWrite write, CancellationToken ct);
}
