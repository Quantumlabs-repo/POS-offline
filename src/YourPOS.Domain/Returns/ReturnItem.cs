using YourPOS.Domain.Common;

namespace YourPOS.Domain.Returns;

/// <summary>An immutable returned line (DATABASE §3.6 <c>return_items</c>), linked to the original sale line.</summary>
public sealed class ReturnItem
{
    private ReturnItem()
    {
    }

    internal ReturnItem(Guid returnId, ReturnLineSpec line)
    {
        Id = Guid.CreateVersion7();
        ReturnId = returnId;
        LineNumber = (short)line.LineNumber;
        SaleItemId = line.SaleItemId;
        ProductId = line.ProductId;
        Quantity = line.Quantity;
        RefundAmount = line.RefundAmount;
        TaxAmount = line.TaxAmount;
        Restocked = line.Restocked;
    }

    public Guid Id { get; private set; }

    public Guid ReturnId { get; private set; }

    public short LineNumber { get; private set; }

    public Guid SaleItemId { get; private set; }

    public Guid ProductId { get; private set; }

    public Quantity Quantity { get; private set; }

    public Money RefundAmount { get; private set; }

    public Money TaxAmount { get; private set; }

    public bool Restocked { get; private set; }
}
