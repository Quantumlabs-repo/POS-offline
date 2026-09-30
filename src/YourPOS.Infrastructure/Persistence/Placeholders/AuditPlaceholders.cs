using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Audit;

namespace YourPOS.Infrastructure.Persistence.Placeholders;

/// <summary>TEMPORARY Phase 1 placeholder; Phase 2 stages AuditLog rows in the scoped DbContext. Throws when used.</summary>
public sealed class NotConfiguredAuditTrail : IAuditTrail
{
    public void Stage(AuditEntry entry)
        => throw new InvalidOperationException("Audit persistence is not configured: IAuditTrail arrives in Phase 2.");
}

/// <summary>TEMPORARY Phase 1 placeholder; Phase 2/4 persist counters in their own transaction. Throws when used.</summary>
public sealed class NotConfiguredSecurityCounterWriter : ISecurityCounterWriter
{
    public Task WriteAsync(SecurityCounterWrite write, CancellationToken ct)
        => throw new InvalidOperationException("Security counters are not configured: ISecurityCounterWriter arrives in Phase 2.");
}

/// <summary>
/// TEMPORARY Phase 1 placeholder for the independent audit writer (Phase 2 writes the row in its own transaction).
/// It logs the entry at Warning instead of throwing, so a Phase 1 authorization denial (<c>permission.denied</c>) does
/// not crash the pipeline. Only the event type and entity reference are logged; metadata is not, because it is
/// unvetted and may be sensitive.
/// </summary>
public sealed partial class LoggingOnlyIndependentAuditWriter(ILogger<LoggingOnlyIndependentAuditWriter> logger) : IIndependentAuditWriter
{
    private readonly ILogger<LoggingOnlyIndependentAuditWriter> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Task WriteAsync(AuditEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        LogNotPersisted(_logger, entry.EventType, entry.EntityType, entry.EntityId);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 1901, Level = LogLevel.Warning,
        Message = "Audit event {AuditEventType} ({AuditEntityType} {AuditEntityId}) was not persisted: audit storage arrives in Phase 2")]
    private static partial void LogNotPersisted(ILogger logger, string auditEventType, string? auditEntityType, string? auditEntityId);
}
