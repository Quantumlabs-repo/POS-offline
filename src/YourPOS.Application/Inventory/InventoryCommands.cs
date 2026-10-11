using YourPOS.Application.Authorization;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Inventory;

/// <summary>What a manual stock change does (P5-5). <c>Quantity</c> is always a non-negative magnitude.</summary>
public enum StockAdjustmentKind
{
    /// <summary><c>INITIAL_STOCK</c> +Quantity at the entered unit cost (required); only while the product has no movements; sets the average (U7).</summary>
    InitialStock,

    /// <summary><c>ADJUSTMENT</c> +Quantity, valued at the current average (average unchanged).</summary>
    Increase,

    /// <summary><c>ADJUSTMENT</c> −Quantity at the current average; never below zero (D3).</summary>
    Decrease,

    /// <summary><c>DAMAGE</c> −Quantity at the current average; never below zero (D3).</summary>
    Damage,

    /// <summary><c>ADJUSTMENT</c> of (counted − on hand) under the row lock (DATABASE.md §7.2); zero difference posts nothing.</summary>
    CountedQuantity,
}

/// <summary>
/// Manual stock change (ARCHITECTURE §3.2, DATABASE.md §7.2): locks the product's inventory row <c>FOR UPDATE</c>, then
/// posts one movement through <c>InventoryItem.Apply</c> (R3) with its cost basis (U7). <paramref name="Reason"/> is
/// required (1–500) except for <see cref="StockAdjustmentKind.InitialStock"/>; <paramref name="UnitCost"/> is required for
/// InitialStock and not allowed otherwise. Audit <c>stock.adjusted</c>, plus <c>product.cost_changed</c> (source
/// <c>initial_stock</c>) when the initial stock changes the average.
/// </summary>
[RequiresPermission(PermissionCodes.InventoryAdjust)]
[Transactional]
public sealed record AdjustStockCommand(
    Guid ProductId,
    StockAdjustmentKind Kind,
    decimal Quantity,
    decimal? UnitCost,
    string? Reason) : ICommand<StockAdjustmentResult>;

/// <summary>The outcome of <see cref="AdjustStockCommand"/>. <see cref="MovementId"/> is null when a count matched the stock.</summary>
public sealed record StockAdjustmentResult(Guid? MovementId, decimal QuantityBefore, decimal QuantityChange, decimal QuantityAfter);

/// <summary>
/// Repairs the stock cache from the authoritative ledger (R12, DATABASE.md §7.4): under the D2 row locks sets
/// <c>quantity_on_hand := Σ quantity_change</c> for <paramref name="ProductIds"/> (null or empty → every product whose cache
/// disagrees with its ledger). Writes no movement, leaves the average cost unchanged; one <c>inventory.cache_rebuilt</c>
/// row per product actually changed {productId, oldQuantity, newQuantity}. Owner only, step-up.
/// </summary>
[RequiresPermission(PermissionCodes.InventoryReconcile)]
[RequiresStepUp]
[Transactional]
public sealed record RebuildInventoryCacheCommand(IReadOnlyList<Guid>? ProductIds = null, Guid? GrantId = null)
    : ICommand<IReadOnlyList<InventoryCacheRebuild>>, IGrantBearer;

/// <summary>One product whose cache was reset.</summary>
public sealed record InventoryCacheRebuild(Guid ProductId, decimal OldQuantity, decimal NewQuantity);

/// <summary>
/// U14 ruling verbatim: Owner-only (<c>inventory.cost.correct</c>, not override-eligible), step-up, Blocked in
/// Restricted/Invalid. <paramref name="NewAverageCost"/> ≥ 0, rounded to 4 dp away from zero; <paramref name="Reason"/>
/// 3–200 characters. Locks the inventory row FOR UPDATE → loads the product (xmin) → sets <c>average_cost</c> → audit
/// <c>product.cost_corrected</c> {productId, oldAverageCost, newAverageCost, quantityOnHand, reason}. Writes NO stock
/// movement and never changes <c>sale_items.unit_cost</c>, <c>stock_movements.unit_cost</c> or any completed document.
/// </summary>
[RequiresPermission(PermissionCodes.InventoryCostCorrect)]
[RequiresStepUp]
[Transactional]
public sealed record CorrectAverageCostCommand(Guid ProductId, decimal NewAverageCost, string Reason, Guid? GrantId = null)
    : ICommand<AverageCostCorrection>, IGrantBearer;

public sealed record AverageCostCorrection(Guid ProductId, decimal OldAverageCost, decimal NewAverageCost, decimal QuantityOnHand);
