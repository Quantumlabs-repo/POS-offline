namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// The single-row, NON-AUTHORITATIVE display copy of the verified license (DATABASE.md §3.12, LICENSING.md). Never read
/// to decide the license mode; overwritten on every startup by the license adapter (Phase 15).
/// </summary>
public sealed class LicenseInformationRecord
{
    /// <summary>Always true (single-row table, <c>CHECK (id)</c>).</summary>
    public bool Id { get; set; } = true;

    public string LicenseId { get; set; } = string.Empty;

    public string LicenseeName { get; set; } = string.Empty;

    public string BusinessName { get; set; } = string.Empty;

    public string Edition { get; set; } = string.Empty;

    public DateTimeOffset ValidFrom { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public int AllowedCheckoutCount { get; set; }

    public DateTimeOffset LastRefreshedAt { get; set; }
}
