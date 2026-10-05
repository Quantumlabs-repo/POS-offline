namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// The single-row Owner recovery-code store (DATABASE.md §3.8, SECURITY.md §5.5). The hash is never logged or audited.
/// </summary>
public sealed class OwnerRecoveryRecord
{
    /// <summary>Always true (single-row table, <c>CHECK (id)</c>).</summary>
    public bool Id { get; set; } = true;

    public string CodeHash { get; set; } = string.Empty;

    public int FailedAttemptCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
