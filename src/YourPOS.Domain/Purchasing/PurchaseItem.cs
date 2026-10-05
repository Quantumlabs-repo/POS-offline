using YourPOS.Domain.Common;

namespace YourPOS.Domain.Purchasing;

/// <summary>An immutable purchase line (DATABASE §3.5 <c>purchase_items</c>).</summary>
public sealed class PurchaseItem
{
    private PurchaseItem()
    {
    }

    internal PurchaseItem(Guid purchaseId, PurchaseLineSpec line)
    {
        Id = Guid.CreateVersion7();
        PurchaseId = purchaseId;
        LineNumber = (short)line.LineNumber;
        ProductId = line.ProductId;
        Quantity = line.Quantity;
        UnitCost = line.UnitCost;
        LineTotal = line.LineTotal;
    }

    public Guid Id { get; private set; }

    public Guid PurchaseId { get; private set; }

    public short LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    public Quantity Quantity { get; private set; }

    public Money UnitCost { get; private set; }

    public Money LineTotal { get; private set; }
}
