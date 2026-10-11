using YourPOS.Application.Catalog;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Catalog;

/// <summary>One row of the Products grid. Money stays a decimal (the view formats it); quantities are formatted here with the sale unit's decimals.</summary>
public sealed class ProductRowViewModel
{
    public ProductRowViewModel(ProductSummaryDto dto, IFormatProvider culture)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(culture);
        Id = dto.ProductId;
        Name = dto.Name;
        Sku = dto.Sku ?? string.Empty;
        CategoryName = dto.CategoryName ?? string.Empty;
        SaleUnit = dto.SaleUnit;
        SaleUnitText = LocalizedText.ForEnum(dto.SaleUnit);
        SalePrice = dto.SalePrice;
        QuantityOnHand = dto.QuantityOnHand;
        StockText = QuantityFormatter.Format(dto.QuantityOnHand, StockQuantity.Decimals(dto.SaleUnit), culture);
        IsActive = dto.IsActive;
        IsLowStock = dto.IsLowStock;
        AverageCost = dto.AverageCost;
        (Status, StatusTone) = !dto.IsActive
            ? (LocalizedText.Of("Catalog.Status.Inactive"), BadgeTone.Neutral)
            : dto.QuantityOnHand < 0m
                ? (LocalizedText.Of("Catalog.Status.NegativeStock"), BadgeTone.Danger)
                : dto.IsLowStock
                    ? (LocalizedText.Of("Catalog.Status.LowStock"), BadgeTone.Warning)
                    : (LocalizedText.Of("Catalog.Status.Active"), BadgeTone.Success);
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Sku { get; }

    public string CategoryName { get; }

    public SaleUnit SaleUnit { get; }

    public LocalizedText SaleUnitText { get; }

    public decimal SalePrice { get; }

    public decimal QuantityOnHand { get; }

    public string StockText { get; }

    public bool IsActive { get; }

    public bool IsLowStock { get; }

    /// <summary>Null when the signed-in user may not see cost (SECURITY.md §7.2).</summary>
    public decimal? AverageCost { get; }

    public LocalizedText Status { get; }

    public BadgeTone StatusTone { get; }

    /// <summary>The label of the activate/deactivate action for this row.</summary>
    public LocalizedText ToggleLabel => LocalizedText.Of(IsActive ? "Catalog.Deactivate.Button" : "Catalog.Activate.Button");
}
