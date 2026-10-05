using YourPOS.Domain.Documents;

namespace YourPOS.Infrastructure.Persistence.Records;

/// <summary>
/// A gapless document counter (U2, DATABASE.md §6). Seeded by the initial migration; only <c>next_number</c> moves, and
/// only through <c>IDocumentNumberAllocator</c>'s <c>UPDATE … RETURNING</c> (never EF-tracked changes).
/// </summary>
public sealed class DocumentCounterRecord
{
    public DocumentKind DocumentType { get; set; }

    /// <summary>Display prefix (<c>S</c>, <c>R</c>, <c>P</c>).</summary>
    public string Prefix { get; set; } = string.Empty;

    public long NextNumber { get; set; }
}
