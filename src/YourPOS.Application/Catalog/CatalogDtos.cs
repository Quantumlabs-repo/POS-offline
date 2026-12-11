using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Catalog;

/// <summary>
/// The scan result for the register. No cost data. <see cref="QuantityOnHand"/> lets checkout warn about negative stock (D3).
/// </summary>
public sealed record ProductLookupDto(
    Guid ProductId,
    string Name,
    string? Sku,
    string Barcode,
    SaleUnit SaleUnit,
    decimal SalePrice,
    decimal TaxRatePercent,
    bool IsActive,
    decimal QuantityOnHand);

/// <summary>
/// One row of a product search or list. <see cref="AverageCost"/> is null unless the caller may see cost (P5-2).
/// <see cref="EffectiveMinStock"/> is the product's own minimum or the store default (D11); <see cref="IsLowStock"/> =
/// on hand ≤ effective minimum (negative stock is always low).
/// </summary>
public sealed record ProductSummaryDto(
    Guid ProductId,
    string Name,
    string? Sku,
    Guid? CategoryId,
    string? CategoryName,
    SaleUnit SaleUnit,
    decimal SalePrice,
    decimal TaxRatePercent,
    bool IsActive,
    decimal QuantityOnHand,
    decimal EffectiveMinStock,
    bool IsLowStock,
    decimal? AverageCost);

/// <summary>The product detail. <see cref="AverageCost"/> (full 4 decimals) is null unless the caller may see cost (P5-2).</summary>
public sealed record ProductDetailsDto(
    Guid ProductId,
    string Name,
    string? Sku,
    Guid? CategoryId,
    string? CategoryName,
    SaleUnit SaleUnit,
    decimal SalePrice,
    decimal TaxRatePercent,
    decimal? MinStock,
    decimal EffectiveMinStock,
    bool IsActive,
    decimal QuantityOnHand,
    bool HasStockMovements,
    decimal? AverageCost,
    IReadOnlyList<string> Barcodes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CategoryDto(Guid CategoryId, string Name, bool IsActive, int ProductCount);
