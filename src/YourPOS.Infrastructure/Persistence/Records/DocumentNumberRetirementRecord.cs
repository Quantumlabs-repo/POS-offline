using YourPOS.Domain.Documents;

namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// A document-number range retired by a restore of an older backup (U2-R, DATABASE.md §6). Append-only; written only
/// by the restore routine as <c>yourpos_owner</c>; the app role has SELECT only.
/// </summary>
public sealed class DocumentNumberRetirementRecord
{
    public Guid Id { get; set; }

    public DocumentKind DocumentType { get; set; }

    public long FirstNumber { get; set; }

    public long LastNumber { get; set; }

    public DocumentNumberRetirementReason Reason { get; set; }

    public DateTimeOffset RetiredAt { get; set; }
}

/// <summary>Why a range was retired; <c>RESTORE</c> is the only V1 reason.</summary>
public enum DocumentNumberRetirementReason
{
    Restore,
}
