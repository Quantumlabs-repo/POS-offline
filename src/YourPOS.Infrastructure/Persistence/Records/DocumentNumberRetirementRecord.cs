using YourPOS.Domain.Documents;

namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// A document-number range retired by a restore of an older backup (U2-R) or by an Owner-assisted disaster numbering
/// recovery (P2-1; DATABASE.md §6, BACKUP-RESTORE.md §6a). Append-only; written only by the restore routine as
/// <c>yourpos_owner</c>; the app role has SELECT only.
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

/// <summary>Why a range was retired.</summary>
public enum DocumentNumberRetirementReason
{
    /// <summary>Normal restore: numbers issued after the backup point, known from the replaced DB or the protected mark.</summary>
    Restore,

    /// <summary>
    /// Total machine loss: the protected mark was unavailable and the recovery floor includes the Owner-entered last
    /// issued number (P2-1, BACKUP-RESTORE.md §6a).
    /// </summary>
    DisasterRecovery,
}
