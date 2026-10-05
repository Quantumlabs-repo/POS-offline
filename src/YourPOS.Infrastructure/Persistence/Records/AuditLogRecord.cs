using YourPOS.Application.Abstractions.Audit;

namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// A row of the append-only <c>audit_logs</c> table (DATABASE.md §3.10). Written only through <c>IAuditTrail</c> /
/// <c>IIndependentAuditWriter</c>; never modified or deleted (the app role has SELECT, INSERT only).
/// </summary>
public sealed class AuditLogRecord
{
    public Guid Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string EventType { get; set; } = string.Empty;

    public AuditOutcome Outcome { get; set; }

    public Guid? UserId { get; set; }

    public Guid? ApproverUserId { get; set; }

    /// <summary>The in-memory login session id (SECURITY.md §6.1); not a foreign key.</summary>
    public Guid? SessionId { get; set; }

    public string? EntityType { get; set; }

    public Guid? EntityId { get; set; }

    /// <summary>jsonb object; never secrets.</summary>
    public string? Metadata { get; set; }

    public Guid? CorrelationId { get; set; }
}
