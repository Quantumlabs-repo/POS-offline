namespace YourPOS.Domain.Catalog;

/// <summary>Catalog error codes. Each needs an <c>Error.{Code}</c> resource key once a use case surfaces it.</summary>
public static class CatalogErrors
{
    public const string InvalidSku = "Catalog.InvalidSku";
    public const string InvalidBarcode = "Catalog.InvalidBarcode";
    public const string DuplicateBarcode = "Catalog.DuplicateBarcode";
    public const string BarcodeNotFound = "Catalog.BarcodeNotFound";
}
