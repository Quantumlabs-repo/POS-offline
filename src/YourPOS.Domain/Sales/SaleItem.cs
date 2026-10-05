using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Sales;

/// <summary>
/// An immutable sale line (DATABASE §3.4 <c>sale_items</c>) that snapshots the product name, unit, price, tax rate and
/// average cost at sale time. Reports and returns never read current catalog values for it.
/// </summary>
public sealed class SaleItem
{
    private SaleItem()
    {
    }

    internal SaleItem(Guid saleId, SaleLineSpec line, string productName)
    {
        Id = Guid.CreateVersion7();
        SaleId = saleId;
        LineNumber = (short)line.LineNumber;
        ProductId = line.ProductId;
        ProductName = productName;
        SaleUnit = line.SaleUnit;
        Quantity = line.Quantity;
        UnitPrice = line.UnitPrice;
        LineSubtotal = line.LineSubtotal;
        DiscountAmount = line.DiscountAmount;
        TaxRate = line.TaxRate;
        TaxAmount = line.TaxAmount;
        LineTotal = line.LineTotal;
        UnitCost = line.UnitCost;
    }

    public Guid Id { get; private set; }

    public Guid SaleId { get; private set; }

    public short LineNumber { get; private set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public SaleUnit SaleUnit { get; private set; }

    public Quantity Quantity { get; private set; }

    public Money UnitPrice { get; private set; }

    /// <summary>round(quantity × unit price).</summary>
    public Money LineSubtotal { get; private set; }

    public Money DiscountAmount { get; private set; }

    public Percentage TaxRate { get; private set; }

    public Money TaxAmount { get; private set; }

    /// <summary>Amount charged for the line: subtotal − discount (+ tax when prices exclude tax).</summary>
    public Money LineTotal { get; private set; }

    /// <summary>Snapshot of the product's average cost at sale time (U7).</summary>
    public Money UnitCost { get; private set; }
}
