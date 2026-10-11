using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The stock cache rows and the append-only ledger (ARCHITECTURE §5, DATABASE.md §7). Stock changes only through
/// <see cref="InventoryItem.Apply"/> on rows returned by <see cref="GetForUpdateAsync"/> (R3).
/// </summary>
public interface IInventoryRepository
{
    /// <summary>
    /// Step 3 of the D2 lock order: <c>SELECT … FOR UPDATE</c> on the <c>inventory_items</c> rows of
    /// <paramref name="productIds"/>, in ascending <c>product_id</c> order (deadlock-safe). The rows stay locked until
    /// the command transaction ends and are tracked, so <see cref="InventoryItem.Apply"/> changes are saved by the
    /// command's SaveChanges. Must run inside the command transaction; throws <see cref="InvalidOperationException"/>
    /// otherwise. Products without an inventory row are absent from the result.
    /// The returned values are always the locked, current ones: a row this scope already loaded (unchanged) is refreshed
    /// after the lock, and a row with a pending change made before the lock throws <see cref="InvalidOperationException"/>
    /// (locks first, changes afterwards; review B2).
    /// </summary>
    Task<IReadOnlyList<InventoryItem>> GetForUpdateAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct);

    /// <summary>
    /// True when the product has at least one ledger row. Call it while holding the product's row lock
    /// (<see cref="GetForUpdateAsync"/>), so the answer cannot change before commit (the <c>INITIAL_STOCK</c> rule).
    /// </summary>
    Task<bool> HasMovementsAsync(Guid productId, CancellationToken ct);

    /// <summary>
    /// Σ <c>quantity_change</c> per product (the authoritative ledger, DATABASE.md §7.1); products without movements map
    /// to zero. Used by <c>RebuildInventoryCacheCommand</c> under the row locks.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> GetLedgerQuantitiesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct);

    /// <summary>Stages a new stock cache row (created in the same transaction as its product).</summary>
    void Add(InventoryItem item);

    /// <summary>Stages a ledger row produced by <see cref="InventoryItem.Apply"/>.</summary>
    void AddMovement(StockMovement movement);
}
