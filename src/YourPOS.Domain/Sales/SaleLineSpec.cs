using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Sales;

/// <summary>
/// One fully priced sale line, as computed by the pricing policy from authoritative product data
/// (ARCHITECTURE §8.1 step 4–6). <see cref="LineNumber"/> runs 1..n in cart order.
/// </summary>
public sealed record SaleLineSpec(
    int LineNumber,
    Guid ProductId,
    string ProductName,
    SaleUnit SaleUnit,
    Quantity Quantity,
    Money UnitPrice,
    Money LineSubtotal,
    Money DiscountAmount,
    Percentage TaxRate,
    Money TaxAmount,
    Money LineTotal,
    Money UnitCost);
