using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Inventory;

/// <summary>
/// Resets the stock cache to the ledger sum (R12, DATABASE.md §7.4) under the D2 row locks. The candidate list from the
/// integrity check is read before the lock; the values are recomputed under it, so only real differences change.
/// No movement, average cost untouched; one <c>inventory.cache_rebuilt</c> row per changed product (P5-6).
/// </summary>
internal sealed class RebuildInventoryCacheHandler(
    IInventoryRepository inventory,
    IDatabaseIntegrityCheck integrity,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<RebuildInventoryCacheCommand, IReadOnlyList<InventoryCacheRebuild>>
{
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IDatabaseIntegrityCheck _integrity = integrity;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<IReadOnlyList<InventoryCacheRebuild>>> HandleAsync(RebuildInventoryCacheCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        Guid[] ids;
        if (command.ProductIds is { Count: > 0 } given)
        {
            ids = [.. given.Distinct()];
        }
        else
        {
            var discrepancies = await _integrity.FindInventoryDiscrepanciesAsync(ct).ConfigureAwait(false);
            ids = [.. discrepancies.Select(row => row.ProductId).Distinct()];
        }

        if (ids.Length == 0)
        {
            return Result.Success<IReadOnlyList<InventoryCacheRebuild>>([]);
        }

        var items = await _inventory.GetForUpdateAsync(ids, ct).ConfigureAwait(false);
        var ledger = await _inventory.GetLedgerQuantitiesAsync(ids, ct).ConfigureAwait(false);

        var now = _clock.UtcNow;
        var rebuilt = new List<InventoryCacheRebuild>();
        foreach (var item in items.OrderBy(row => row.ProductId))
        {
            var ledgerQuantity = ledger.TryGetValue(item.ProductId, out var sum) ? sum : 0m;
            if (item.QuantityOnHand.Value == ledgerQuantity)
            {
                continue;
            }

            var previous = item.RebuildCache(new Quantity(ledgerQuantity), now);
            rebuilt.Add(new InventoryCacheRebuild(item.ProductId, previous.Value, ledgerQuantity));
            _audit.Stage(new AuditEntry(
                StockAuditEvents.InventoryCacheRebuilt,
                AuditEntityTypes.Product,
                item.ProductId.ToString(),
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["productId"] = item.ProductId,
                    ["oldQuantity"] = previous.Value,
                    ["newQuantity"] = ledgerQuantity,
                }));
        }

        return Result.Success<IReadOnlyList<InventoryCacheRebuild>>(rebuilt);
    }
}
