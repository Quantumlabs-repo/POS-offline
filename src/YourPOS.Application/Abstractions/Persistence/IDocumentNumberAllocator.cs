using YourPOS.Domain.Documents;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// Gapless document numbers (U2, DATABASE.md §6): <c>UPDATE document_counters SET next_number = next_number + 1 …
/// RETURNING next_number - 1</c> on the command's own connection and transaction. The counter row stays locked until
/// COMMIT/ROLLBACK, so a rolled-back command returns its number. Call it LAST among the ordered locks (D2 step 4),
/// after all validation that can fail cheaply.
/// </summary>
public interface IDocumentNumberAllocator
{
    /// <summary>
    /// Allocates the next number of <paramref name="kind"/>. Throws <see cref="InvalidOperationException"/> when no
    /// command transaction is active (an allocation outside a transaction would commit immediately and could leave a gap)
    /// or when the counter row is missing (a broken installation).
    /// </summary>
    Task<long> NextAsync(DocumentKind kind, CancellationToken ct);
}
