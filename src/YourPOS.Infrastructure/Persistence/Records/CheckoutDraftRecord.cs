namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// The crash-recovery draft row (U4, DATABASE.md §3.4). Mapped for the model, reads and the schema; writes go through
/// <c>CheckoutDraftStore</c> (upsert and staged delete), never through tracked changes.
/// </summary>
public sealed class CheckoutDraftRecord
{
    public string TerminalId { get; set; } = "main";

    public Guid CartId { get; set; }

    public Guid UserId { get; set; }

    public Guid? CashSessionId { get; set; }

    /// <summary>jsonb object.</summary>
    public string Payload { get; set; } = "{}";

    public int PayloadVersion { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
