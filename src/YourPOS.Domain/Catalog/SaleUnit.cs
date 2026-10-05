namespace YourPOS.Domain.Catalog;

/// <summary>How a product is sold (<c>products.sale_unit</c>, <c>CHECK IN ('EACH','KG','L','M')</c>). <see cref="Each"/> requires integral quantities.</summary>
public enum SaleUnit
{
    Each,
    Kg,
    L,
    M,
}
