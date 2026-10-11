using YourPOS.Application.Catalog;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// A category choice in a filter or a picker. <see cref="Label"/> is the user-data category name, or a
/// <see cref="LocalizedText"/> for the "all"/"none" entries; render it with <c>{loc:TrBinding Label}</c>.
/// </summary>
public sealed record CategoryOption(Guid? Id, object Label)
{
    public static CategoryOption All { get; } = new(null, LocalizedText.Of("Catalog.Filter.AllCategories"));

    public static CategoryOption None { get; } = new(null, LocalizedText.Of("Catalog.Category.None"));

    public static CategoryOption From(CategoryDto category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new CategoryOption(category.CategoryId, category.Name);
    }
}

/// <summary>A status filter entry of the product list.</summary>
public sealed record ProductStatusOption(ProductStatusFilter Value, LocalizedText Label)
{
    public static IReadOnlyList<ProductStatusOption> All { get; } =
    [
        new(ProductStatusFilter.Active, LocalizedText.Of("Catalog.Status.Active")),
        new(ProductStatusFilter.Inactive, LocalizedText.Of("Catalog.Status.Inactive")),
        new(ProductStatusFilter.All, LocalizedText.Of("Catalog.Status.All")),
    ];
}

/// <summary>A sort entry of the product list.</summary>
public sealed record ProductSortOption(ProductSortField Value, LocalizedText Label)
{
    public static IReadOnlyList<ProductSortOption> All { get; } =
    [
        new(ProductSortField.Name, LocalizedText.Of("Catalog.Sort.Name")),
        new(ProductSortField.Sku, LocalizedText.Of("Catalog.Sort.Sku")),
        new(ProductSortField.SalePrice, LocalizedText.Of("Catalog.Sort.Price")),
        new(ProductSortField.QuantityOnHand, LocalizedText.Of("Catalog.Sort.Stock")),
        new(ProductSortField.UpdatedAt, LocalizedText.Of("Catalog.Sort.Updated")),
    ];
}

/// <summary>A sale-unit entry of the product editor (label = <c>Enum.SaleUnit.*</c>).</summary>
public sealed record SaleUnitOption(SaleUnit Value, LocalizedText Label)
{
    public static IReadOnlyList<SaleUnitOption> All { get; } =
    [
        .. Enum.GetValues<SaleUnit>().Select(unit => new SaleUnitOption(unit, LocalizedText.ForEnum(unit))),
    ];

    public static SaleUnitOption For(SaleUnit unit) => All.First(option => option.Value == unit);
}

/// <summary>How many decimals a stock quantity is shown with: whole numbers for pieces, three for weights and volumes.</summary>
public static class StockQuantity
{
    public static int Decimals(SaleUnit unit) => unit == SaleUnit.Each ? 0 : 3;

    /// <summary>Shows a whole quantity without decimals and a fractional one with three (rows that do not know their sale unit).</summary>
    public static string Display(decimal quantity, IFormatProvider culture)
        => YourPOS.Presentation.Formatting.QuantityFormatter.Format(quantity, quantity == Math.Truncate(quantity) ? 0 : 3, culture);
}
