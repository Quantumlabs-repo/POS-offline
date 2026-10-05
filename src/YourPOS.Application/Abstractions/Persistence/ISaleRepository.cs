using YourPOS.Domain.Sales;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>Completed, immutable sales (ARCHITECTURE §5). A sale row exists only once completed (DATABASE.md §3.4).</summary>
public interface ISaleRepository
{
    /// <summary>The sale with its items and payments, or null.</summary>
    Task<Sale?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Step 2 of the D2 lock order (returns only): <c>pg_advisory_xact_lock(hashtextextended('sale:' || id, 0))</c>,
    /// held until the command transaction ends. An advisory lock is used because the app role has no UPDATE on
    /// <c>sales</c> and therefore cannot <c>SELECT … FOR UPDATE</c> it (DATABASE.md §3.6). Must run inside the command
    /// transaction; throws <see cref="InvalidOperationException"/> otherwise.
    /// </summary>
    Task LockForReturnAsync(Guid saleId, CancellationToken ct);

    void Add(Sale sale);
}
