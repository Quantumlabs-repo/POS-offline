namespace YourPOS.Domain.Inventory;

/// <summary>
/// The source document line of a stock movement (<c>ck_stock_movements_source</c>): a sale item for
/// <see cref="StockMovementType.Sale"/>, a purchase item for <see cref="StockMovementType.Purchase"/>, a return item for
/// <see cref="StockMovementType.Return"/>, and <see cref="None"/> for manual adjustments, damage and initial stock.
/// </summary>
public readonly record struct StockMovementSource
{
    private StockMovementSource(Guid? saleItemId, Guid? purchaseItemId, Guid? returnItemId)
    {
        SaleItemId = saleItemId;
        PurchaseItemId = purchaseItemId;
        ReturnItemId = returnItemId;
    }

    public static StockMovementSource None => default;

    public Guid? SaleItemId { get; }

    public Guid? PurchaseItemId { get; }

    public Guid? ReturnItemId { get; }

    public static StockMovementSource ForSaleItem(Guid saleItemId) => new(NotEmpty(saleItemId), null, null);

    public static StockMovementSource ForPurchaseItem(Guid purchaseItemId) => new(null, NotEmpty(purchaseItemId), null);

    public static StockMovementSource ForReturnItem(Guid returnItemId) => new(null, null, NotEmpty(returnItemId));

    /// <summary>True when exactly the source column required by <paramref name="type"/> is set and the others are null.</summary>
    public bool Matches(StockMovementType type) => type switch
    {
        StockMovementType.Sale => SaleItemId is not null && PurchaseItemId is null && ReturnItemId is null,
        StockMovementType.Purchase => PurchaseItemId is not null && SaleItemId is null && ReturnItemId is null,
        StockMovementType.Return => ReturnItemId is not null && SaleItemId is null && PurchaseItemId is null,
        _ => SaleItemId is null && PurchaseItemId is null && ReturnItemId is null,
    };

    private static Guid NotEmpty(Guid id)
        => id == Guid.Empty ? throw new ArgumentException("Source line id must not be empty.", nameof(id)) : id;
}
