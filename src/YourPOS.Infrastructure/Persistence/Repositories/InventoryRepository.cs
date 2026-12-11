using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="IInventoryRepository"/>: ordered row locks on the stock cache (DATABASE.md §7.2, D2 step 3).</summary>
public sealed class InventoryRepository(PosDbContext context) : IInventoryRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    /// <remarks>
    /// <para>
    /// EF Core identity resolution never overwrites an entity that the scope already tracks: a row read before the lock
    /// would come back from <c>FOR UPDATE</c> with its old, possibly stale quantity and average cost, and that stale cost
    /// would be copied into <c>sale_items.unit_cost</c> (review B2). So rows that were already tracked are handled
    /// explicitly:
    /// </para>
    /// <list type="bullet">
    /// <item>Unchanged: refreshed from the database after the lock is held. An unmodified instance is only an earlier
    /// snapshot, so refreshing it loses nothing and makes the post-lock values authoritative, while the caller's
    /// reference stays valid.</item>
    /// <item>Added, Modified or Deleted: <see cref="InvalidOperationException"/> before any lock is taken. Such an instance
    /// cannot be refreshed without discarding its pending change, and a pending stock change made without the row lock
    /// breaks R3 and the D2 order (locks first, then changes): a programming error, never a runtime condition.</item>
    /// </list>
    /// <para>Unchanged tracked <see cref="Product"/> entities of the same ids are refreshed after the lock too, so the
    /// price and <c>average_cost</c> a posting reads afterwards are current even if the product was loaded earlier.</para>
    /// </remarks>
    public async Task<IReadOnlyList<InventoryItem>> GetForUpdateAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        _context.Database.RequireTransaction(nameof(GetForUpdateAsync));
        if (productIds.Count == 0)
        {
            return [];
        }

        var ids = productIds.Distinct().ToArray();
        var requested = ids.ToHashSet();
        var alreadyTracked = _context.ChangeTracker.Entries<InventoryItem>()
            .Where(entry => requested.Contains(entry.Entity.ProductId))
            .ToList();
        if (alreadyTracked.Find(entry => entry.State != EntityState.Unchanged) is { } pending)
        {
            throw new InvalidOperationException(
                $"The inventory row of product {pending.Entity.ProductId} has a pending {pending.State} change made before " +
                "GetForUpdateAsync locked it. Stock rows are locked first and changed only afterwards (D2, R3).");
        }

        // xmin is a system column (not in *): selected explicitly for the concurrency token. ORDER BY product_id makes the
        // lock acquisition order deterministic across commands and future terminals. Not composed, so EF runs it as is.
        var items = await _context.InventoryItems
            .FromSql($"SELECT ii.*, ii.xmin FROM pos.inventory_items ii WHERE ii.product_id = ANY({ids}) ORDER BY ii.product_id FOR UPDATE")
            .ToListAsync(ct).ConfigureAwait(false);

        // The rows are locked now: a refresh reads exactly what the lock protects.
        foreach (var entry in alreadyTracked)
        {
            await entry.ReloadAsync(ct).ConfigureAwait(false);
        }

        // The same holds for the products of these rows: a product loaded before the lock (unchanged) would keep the
        // average_cost it had then, and a posting would copy it into history. Products with a pending change are left
        // to their xmin token (ProductRepository remarks).
        var staleProducts = _context.ChangeTracker.Entries<Product>()
            .Where(entry => entry.State == EntityState.Unchanged && requested.Contains(entry.Entity.Id))
            .ToList();
        foreach (var entry in staleProducts)
        {
            await entry.ReloadAsync(ct).ConfigureAwait(false);
        }

        return items;
    }

    public Task<bool> HasMovementsAsync(Guid productId, CancellationToken ct)
        => _context.StockMovements.AnyAsync(movement => movement.ProductId == productId, ct);

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetLedgerQuantitiesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        var ids = productIds.Distinct().ToArray();
        var result = ids.ToDictionary(id => id, _ => 0m);
        if (ids.Length == 0)
        {
            return result;
        }

        // Served by ix_stock_movements_product_id_seq; Quantity is mapped to numeric(18,3), summed in the database.
        var sums = await _context.Database
            .SqlQuery<LedgerSum>($"SELECT product_id AS \"ProductId\", COALESCE(SUM(quantity_change), 0) AS \"Quantity\" FROM pos.stock_movements WHERE product_id = ANY({ids}) GROUP BY product_id")
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var sum in sums)
        {
            result[sum.ProductId] = sum.Quantity;
        }

        return result;
    }

    public void Add(InventoryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _context.InventoryItems.Add(item);
    }

    public void AddMovement(StockMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        _context.StockMovements.Add(movement);
    }
}

/// <summary>Row shape of the ledger sum query.</summary>
internal sealed record LedgerSum(Guid ProductId, decimal Quantity);
