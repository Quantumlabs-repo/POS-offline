using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Messaging;
using YourPOS.Infrastructure.Persistence.Configurations.Audit;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Audit;

/// <summary>
/// Turns an <see cref="AuditEntry"/> into an <c>audit_logs</c> row (DATABASE.md §3.10, SECURITY.md §13.2): UUIDv7 id,
/// time from <see cref="IClock"/>, actor and session from <see cref="AuditEntry.ActorUserId"/> /
/// <see cref="AuditEntry.ActorSessionId"/> when given, else from <see cref="ICurrentUser"/> (system events: no user,
/// <c>metadata.actor = "system"</c>), the dispatch's correlation id and consumed override approver. The ambient
/// Application services are resolved from the scope on use, so Infrastructure-only containers still validate.
/// </summary>
public sealed partial class AuditRecordFactory(IClock clock, IServiceProvider services)
{
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));

    public static bool IsValidEventType(string? eventType) => eventType is not null && EventTypeFormat().IsMatch(eventType);

    public AuditLogRecord Create(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!IsValidEventType(entry.EventType))
        {
            throw new ArgumentException(
                $"Audit event type '{entry.EventType}' does not follow <entity>.<past_tense_action> (DATABASE.md §3.10).", nameof(entry));
        }

        Guid? entityId = null;
        if (entry.EntityId is not null)
        {
            entityId = Guid.TryParse(entry.EntityId, out var parsed)
                ? parsed
                : throw new ArgumentException("Audit entity ids are UUIDs (audit_logs.entity_id).", nameof(entry));
        }

        var currentUser = _services.GetRequiredService<ICurrentUser>();
        var metadata = entry.Metadata ?? new Dictionary<string, object?>();
        if (currentUser.IsSystem && !metadata.ContainsKey(AuditMetadataSerializer.ActorKey))
        {
            metadata = new Dictionary<string, object?>(metadata, StringComparer.Ordinal)
            {
                [AuditMetadataSerializer.ActorKey] = AuditMetadataSerializer.SystemActor,
            };
        }

        var correlationId = _services.GetService<ICorrelationContext>()?.CorrelationId;
        var approver = entry.ApproverUserId ?? _services.GetService<IAuthorizationContext>()?.ConsumedOverride?.ApproverUserId;

        return new AuditLogRecord
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = _clock.UtcNow.ToUniversalTime(),
            EventType = entry.EventType,
            Outcome = entry.Outcome ?? DefaultOutcome(entry.EventType),
            UserId = entry.ActorUserId ?? (currentUser.IsSystem ? null : currentUser.UserId),
            ApproverUserId = approver,
            SessionId = entry.ActorUserId is not null ? entry.ActorSessionId : currentUser.IsSystem ? null : currentUser.SessionId,
            EntityType = entry.EntityType,
            EntityId = entityId,
            Metadata = AuditMetadataSerializer.Serialize(metadata),
            CorrelationId = correlationId is { } id && id != Guid.Empty ? id : null,
        };
    }

    /// <summary><c>*.denied</c> → DENIED; <c>*.failed</c> / <c>*_failed</c> → FAILURE; otherwise SUCCESS.</summary>
    public static AuditOutcome DefaultOutcome(string eventType)
    {
        ArgumentNullException.ThrowIfNull(eventType);
        var action = eventType[(eventType.IndexOf('.', StringComparison.Ordinal) + 1)..];
        return action switch
        {
            "denied" => AuditOutcome.Denied,
            "failed" => AuditOutcome.Failure,
            _ when action.EndsWith("_failed", StringComparison.Ordinal) => AuditOutcome.Failure,
            _ => AuditOutcome.Success,
        };
    }

    [GeneratedRegex(AuditLogConfiguration.EventTypePattern, RegexOptions.CultureInvariant)]
    private static partial Regex EventTypeFormat();
}
