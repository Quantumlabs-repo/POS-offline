namespace YourPOS.Application.Abstractions.Audit;

/// <summary>
/// A language-neutral audit record (SECURITY.md §13; event codes <c>entity.past_tense_action</c>).
/// The actor, session and timestamp are filled in by the implementation from ICurrentUser and IClock.
/// Metadata must never contain secrets.
/// </summary>
public sealed record AuditEntry(
    string EventType,
    string? EntityType,
    string? EntityId,
    IReadOnlyDictionary<string, object?> Metadata);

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
