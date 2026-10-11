using YourPOS.Application.Inventory;
using YourPOS.Domain.Inventory;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Inventory;

/// <summary>One row of the stock levels grid.</summary>
public sealed class StockLevelRowViewModel
{
    public StockLevelRowViewModel(StockLevelDto dto, IFormatProvider culture)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(culture);
        ProductId = dto.ProductId;
        Name = dto.Name;
        Sku = dto.Sku ?? string.Empty;
        CategoryName = dto.CategoryName ?? string.Empty;
        QuantityOnHand = dto.QuantityOnHand;
        QuantityText = StockQuantity.Display(dto.QuantityOnHand, culture);
        MinStockText = StockQuantity.Display(dto.EffectiveMinStock, culture);
        AverageCost = dto.AverageCost;
        StockValue = dto.StockValue;
        IsActive = dto.IsActive;
        (Status, StatusTone) = !dto.IsActive
            ? (LocalizedText.Of("Catalog.Status.Inactive"), BadgeTone.Neutral)
            : dto.QuantityOnHand < 0m
                ? (LocalizedText.Of("Catalog.Status.NegativeStock"), BadgeTone.Danger)
                : dto.IsLowStock
                    ? (LocalizedText.Of("Catalog.Status.LowStock"), BadgeTone.Warning)
                    : (LocalizedText.Of("Stock.Status.InStock"), BadgeTone.Success);
    }

    public Guid ProductId { get; }

    public string Name { get; }

    public string Sku { get; }

    public string CategoryName { get; }

    public decimal QuantityOnHand { get; }

    public string QuantityText { get; }

    public string MinStockText { get; }

    /// <summary>Null when the user may not see cost.</summary>
    public decimal? AverageCost { get; }

    /// <summary>Quantity on hand times the average cost; null when the user may not see cost.</summary>
    public decimal? StockValue { get; }

    public bool IsActive { get; }

    public LocalizedText Status { get; }

    public BadgeTone StatusTone { get; }
}

/// <summary>One row of the stock movement history (newest first).</summary>
public sealed class StockMovementRowViewModel
{
    public StockMovementRowViewModel(StockMovementDto dto, IFormatProvider culture, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(dto);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(zone);
        MovementId = dto.MovementId;
        Seq = dto.Seq;
        ProductName = dto.ProductName;
        Type = LocalizedText.ForEnum(dto.MovementType);
        TypeTone = dto.MovementType switch
        {
            StockMovementType.Sale => BadgeTone.Info,
            StockMovementType.Damage => BadgeTone.Danger,
            StockMovementType.Adjustment => BadgeTone.Warning,
            _ => BadgeTone.Neutral,
        };
        QuantityChange = dto.QuantityChange;
        ChangeText = (dto.QuantityChange > 0m ? "+" : string.Empty) + StockQuantity.Display(dto.QuantityChange, culture);
        QuantityAfterText = StockQuantity.Display(dto.QuantityAfter, culture);
        UnitCost = dto.UnitCost;
        Reason = dto.Reason ?? string.Empty;
        Username = dto.Username;
        OccurredAtText = TimeZoneInfo.ConvertTime(dto.OccurredAt, zone).ToString("g", culture);
    }

    public Guid MovementId { get; }

    public long Seq { get; }

    public string ProductName { get; }

    public LocalizedText Type { get; }

    public BadgeTone TypeTone { get; }

    public decimal QuantityChange { get; }

    /// <summary>Signed change: "+5", or a true minus sign for removals.</summary>
    public string ChangeText { get; }

    public string QuantityAfterText { get; }

    /// <summary>Null when the user may not see cost.</summary>
    public decimal? UnitCost { get; }

    public string Reason { get; }

    public string Username { get; }

    public string OccurredAtText { get; }
}

/// <summary>A movement-type filter entry; <see cref="Type"/> null means all types.</summary>
public sealed record MovementTypeOption(StockMovementType? Type, LocalizedText Label)
{
    public static IReadOnlyList<MovementTypeOption> All { get; } =
    [
        new(null, LocalizedText.Of("Stock.Filter.AllTypes")),
        .. Enum.GetValues<StockMovementType>().Select(type => new MovementTypeOption(type, LocalizedText.ForEnum(type))),
    ];
}
