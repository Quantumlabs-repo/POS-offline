namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// One business-settings section (DATABASE.md §11): <c>key</c> → typed JSON document. Phase 16 maps sections to typed
/// records; concurrent edits are detected through <c>xmin</c>.
/// </summary>
public sealed class ApplicationSettingRecord
{
    public string Key { get; set; } = string.Empty;

    /// <summary>jsonb object (the section document).</summary>
    public string Value { get; set; } = "{}";

    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Null for migration-seeded defaults.</summary>
    public Guid? UpdatedByUserId { get; set; }
}
