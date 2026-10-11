namespace YourPOS.Domain.Catalog;

/// <summary>Catalog error codes. Each has an <c>Error.{Code}</c> resource key in both languages.</summary>
public static class CatalogErrors
{
    public const string InvalidSku = "Catalog.InvalidSku";
    public const string InvalidBarcode = "Catalog.InvalidBarcode";
    public const string DuplicateBarcode = "Catalog.DuplicateBarcode";

    /// <summary>The product does not carry this barcode (RemoveBarcode).</summary>
    public const string BarcodeNotFound = "Catalog.BarcodeNotFound";

    /// <summary>No product has the scanned/entered barcode (FindProductByBarcodeQuery).</summary>
    public const string UnknownBarcode = "Catalog.UnknownBarcode";

    /// <summary>Another product already uses this SKU (case-insensitive, <c>ux_products_sku_ci</c>).</summary>
    public const string DuplicateSku = "Catalog.DuplicateSku";

    /// <summary>Another category already has this name (case-insensitive, <c>ux_categories_name_ci</c>).</summary>
    public const string DuplicateCategoryName = "Catalog.DuplicateCategoryName";

    public const string ProductNotFound = "Catalog.ProductNotFound";
    public const string CategoryNotFound = "Catalog.CategoryNotFound";

    /// <summary>A product can only be created in, or moved to, an active category (ARCHITECTURE §3.1).</summary>
    public const string CategoryInactive = "Catalog.CategoryInactive";

    /// <summary>Name is required (1–200 characters for products, 1–100 for categories).</summary>
    public const string InvalidName = "Catalog.InvalidName";

    /// <summary>A price was negative or outside numeric(19,4).</summary>
    public const string InvalidPrice = "Catalog.InvalidPrice";

    /// <summary>A tax rate outside 0–100 or with more than 4 decimals.</summary>
    public const string InvalidTaxRate = "Catalog.InvalidTaxRate";

    /// <summary>A minimum stock below zero or with more than 3 decimals.</summary>
    public const string InvalidMinStock = "Catalog.InvalidMinStock";

    /// <summary>A product carries at most <see cref="Product.MaxBarcodes"/> barcodes.</summary>
    public const string TooManyBarcodes = "Catalog.TooManyBarcodes";
}
