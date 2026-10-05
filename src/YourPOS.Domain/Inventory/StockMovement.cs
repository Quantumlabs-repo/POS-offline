using YourPOS.Domain.Common;

namespace YourPOS.Domain.Inventory;

/// <summary>
/// One append-only entry of the authoritative stock ledger (DATABASE §3.2 <c>stock_movements</c>). Created only by
/// <see cref="InventoryItem.Apply"/>. <see cref="Seq"/> is the database identity (<c>GENERATED ALWAYS</c>); it is
/// zero until the row is inserted.
/// </summary>
public sealed class StockMovement
{
    public const int ReasonMaxLength = 500;

    private StockMovement()
    {
    }

    internal StockMovement(
        Guid productId,
        StockMovementType movementType,
        Quantity quantityChange,
        Quantity quantityAfter,
        Money unitCost,
        StockMovementSource source,
        string? reason,
        Guid userId,
        DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        ProductId = productId;
        MovementType = movementType;
        QuantityChange = quantityChange;
        QuantityAfter = quantityAfter;
        UnitCost = unitCost;
        SaleItemId = source.SaleItemId;
        PurchaseItemId = source.PurchaseItemId;
        ReturnItemId = source.ReturnItemId;
        Reason = reason;
        UserId = userId;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    public long Seq { get; private set; }

    public Guid ProductId { get; private set; }

    public StockMovementType MovementType { get; private set; }

    /// <summary>Signed, never zero.</summary>
    public Quantity QuantityChange { get; private set; }

    /// <summary>The product's <c>quantity_on_hand</c> immediately after this movement.</summary>
    public Quantity QuantityAfter { get; private set; }

    /// <summary>Cost basis of the movement (U7, DATABASE §7.5).</summary>
    public Money UnitCost { get; private set; }

    public Guid? SaleItemId { get; private set; }

    public Guid? PurchaseItemId { get; private set; }

    public Guid? ReturnItemId { get; private set; }

    public string? Reason { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }
}
