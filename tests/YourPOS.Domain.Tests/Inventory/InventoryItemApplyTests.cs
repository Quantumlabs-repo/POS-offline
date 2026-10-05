using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Domain.Tests.Inventory;

public sealed class InventoryItemApplyTests
{
    private static readonly Guid ProductId = Guid.CreateVersion7();
    private static readonly Money Cost = new(2.5m);

    public static TheoryData<StockMovementType, decimal, string> ValidPostings => new()
    {
        { StockMovementType.Purchase, 5m, "purchase" },
        { StockMovementType.Return, 1m, "return" },
        { StockMovementType.InitialStock, 10m, "none" },
        { StockMovementType.Sale, -2m, "sale" },
        { StockMovementType.Damage, -1m, "none" },
        { StockMovementType.Adjustment, 3m, "none" },
        { StockMovementType.Adjustment, -3m, "none" },
    };

    public static TheoryData<StockMovementType, decimal> WrongSigns => new()
    {
        { StockMovementType.Purchase, -1m },
        { StockMovementType.Return, -1m },
        { StockMovementType.InitialStock, -1m },
        { StockMovementType.Sale, 1m },
        { StockMovementType.Damage, 1m },
        { StockMovementType.Purchase, 0m },
        { StockMovementType.Sale, 0m },
        { StockMovementType.Adjustment, 0m },
    };

    public static TheoryData<StockMovementType, string> WrongSources => new()
    {
        { StockMovementType.Sale, "none" },
        { StockMovementType.Sale, "purchase" },
        { StockMovementType.Purchase, "sale" },
        { StockMovementType.Purchase, "none" },
        { StockMovementType.Return, "sale" },
        { StockMovementType.Adjustment, "sale" },
        { StockMovementType.Damage, "return" },
        { StockMovementType.InitialStock, "purchase" },
    };

    [Theory]
    [MemberData(nameof(ValidPostings))]
    public void Apply_ValidPosting_CreatesMovementAndUpdatesCache(StockMovementType type, decimal qty, string source)
    {
        var item = ItemWithStock(5m);
        var src = Source(source);

        var result = item.Apply(type, new Quantity(qty), Cost, src, TestData.UserId, "counted", allowNegativeSale: false, TestData.Now.AddMinutes(1));

        result.IsSuccess.ShouldBeTrue();
        var movement = result.Value;
        movement.ProductId.ShouldBe(ProductId);
        movement.MovementType.ShouldBe(type);
        movement.QuantityChange.ShouldBe(new Quantity(qty));
        movement.QuantityAfter.ShouldBe(new Quantity(5m + qty));
        movement.UnitCost.ShouldBe(Cost);
        movement.UserId.ShouldBe(TestData.UserId);
        movement.OccurredAt.ShouldBe(TestData.Now.AddMinutes(1));
        movement.Id.Version.ShouldBe(7);
        movement.Seq.ShouldBe(0);
        movement.SaleItemId.ShouldBe(src.SaleItemId);
        movement.PurchaseItemId.ShouldBe(src.PurchaseItemId);
        movement.ReturnItemId.ShouldBe(src.ReturnItemId);
        item.QuantityOnHand.ShouldBe(new Quantity(5m + qty));
        item.UpdatedAt.ShouldBe(TestData.Now.AddMinutes(1));
    }

    [Theory]
    [MemberData(nameof(WrongSigns))]
    public void Apply_WrongSign_Throws(StockMovementType type, decimal qty)
    {
        var item = ItemWithStock(5m);
        Should.Throw<ArgumentOutOfRangeException>(() =>
            item.Apply(type, new Quantity(qty), Cost, SourceFor(type), TestData.UserId, "reason", true, TestData.Now));
        item.QuantityOnHand.ShouldBe(new Quantity(5m));
    }

    [Theory]
    [MemberData(nameof(WrongSources))]
    public void Apply_SourceNotMatchingType_Throws(StockMovementType type, string source)
    {
        var item = ItemWithStock(5m);
        Should.Throw<ArgumentException>(() =>
            item.Apply(type, SignedOne(type), Cost, Source(source), TestData.UserId, "reason", true, TestData.Now));
    }

    [Fact]
    public void Apply_NegativeUnitCost_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            ItemWithStock(1m).Apply(StockMovementType.Purchase, new Quantity(1m), new Money(-0.01m), Source("purchase"), TestData.UserId, null, true, TestData.Now));

    [Fact]
    public void Apply_ZeroUnitCost_Allowed()
        => ItemWithStock(1m).Apply(StockMovementType.Purchase, new Quantity(1m), Money.Zero, Source("purchase"), TestData.UserId, null, true, TestData.Now)
            .IsSuccess.ShouldBeTrue();

    [Fact]
    public void Apply_NonUtcInstant_Throws()
        => Should.Throw<ArgumentException>(() =>
            ItemWithStock(1m).Apply(StockMovementType.Purchase, new Quantity(1m), Cost, Source("purchase"), TestData.UserId, null, true, new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.FromHours(3))));

    [Fact]
    public void Apply_EmptyUser_Throws()
        => Should.Throw<ArgumentException>(() =>
            ItemWithStock(1m).Apply(StockMovementType.Purchase, new Quantity(1m), Cost, Source("purchase"), Guid.Empty, null, true, TestData.Now));

    [Theory]
    [InlineData(StockMovementType.Adjustment, null)]
    [InlineData(StockMovementType.Adjustment, "   ")]
    [InlineData(StockMovementType.Damage, null)]
    [InlineData(StockMovementType.Damage, "")]
    public void Apply_AdjustmentOrDamageWithoutReason_ReturnsReasonRequired(StockMovementType type, string? reason)
    {
        var item = ItemWithStock(5m);
        var result = item.Apply(type, new Quantity(-1m), Cost, StockMovementSource.None, TestData.UserId, reason, true, TestData.Now);
        result.Error!.Code.ShouldBe(InventoryErrors.ReasonRequired);
        item.QuantityOnHand.ShouldBe(new Quantity(5m));
    }

    [Fact]
    public void Apply_ReasonTooLong_ReturnsReasonTooLong()
        => ItemWithStock(5m).Apply(StockMovementType.Damage, new Quantity(-1m), Cost, StockMovementSource.None, TestData.UserId, new string('x', 501), true, TestData.Now)
            .Error!.Code.ShouldBe(InventoryErrors.ReasonTooLong);

    [Fact]
    public void Apply_Reason_IsTrimmed()
        => ItemWithStock(5m).Apply(StockMovementType.Damage, new Quantity(-1m), Cost, StockMovementSource.None, TestData.UserId, "  broken  ", true, TestData.Now)
            .Value.Reason.ShouldBe("broken");

    [Fact]
    public void Apply_SaleIntoNegative_AllowedWhenSettingTrue()
    {
        var item = ItemWithStock(1m);
        var result = item.Apply(StockMovementType.Sale, new Quantity(-3m), Cost, Source("sale"), TestData.UserId, null, allowNegativeSale: true, TestData.Now);
        result.Value.QuantityAfter.ShouldBe(new Quantity(-2m));
        item.QuantityOnHand.ShouldBe(new Quantity(-2m));
    }

    [Fact]
    public void Apply_SaleIntoNegative_RejectedWhenSettingFalse()
    {
        var item = ItemWithStock(1m);
        var result = item.Apply(StockMovementType.Sale, new Quantity(-3m), Cost, Source("sale"), TestData.UserId, null, allowNegativeSale: false, TestData.Now);
        result.Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        result.Error.Args!["quantityOnHand"].ShouldBe(1m);
        item.QuantityOnHand.ShouldBe(new Quantity(1m));
    }

    [Fact]
    public void Apply_SaleToExactlyZero_AllowedWhenSettingFalse()
        => ItemWithStock(3m).Apply(StockMovementType.Sale, new Quantity(-3m), Cost, Source("sale"), TestData.UserId, null, false, TestData.Now)
            .Value.QuantityAfter.ShouldBe(Quantity.Zero);

    [Theory]
    [InlineData(StockMovementType.Adjustment)]
    [InlineData(StockMovementType.Damage)]
    public void Apply_AdjustmentOrDamageBelowZero_RejectedEvenWhenNegativeSalesAllowed(StockMovementType type)
    {
        var item = ItemWithStock(1m);
        item.Apply(type, new Quantity(-2m), Cost, StockMovementSource.None, TestData.UserId, "count", allowNegativeSale: true, TestData.Now)
            .Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        item.QuantityOnHand.ShouldBe(new Quantity(1m));
    }

    [Fact]
    public void Apply_PositiveAdjustmentLeavingBalanceNegative_AllowedTowardZero()
    {
        var item = ItemWithStock(1m);
        item.Apply(StockMovementType.Sale, new Quantity(-5m), Cost, Source("sale"), TestData.UserId, null, true, TestData.Now);

        item.Apply(StockMovementType.Adjustment, new Quantity(2m), Cost, StockMovementSource.None, TestData.UserId, "found", true, TestData.Now)
            .Value.QuantityAfter.ShouldBe(new Quantity(-2m));
        item.Apply(StockMovementType.Adjustment, new Quantity(-1m), Cost, StockMovementSource.None, TestData.UserId, "recount", true, TestData.Now)
            .Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        item.Apply(StockMovementType.Adjustment, new Quantity(2m), Cost, StockMovementSource.None, TestData.UserId, "counted", true, TestData.Now)
            .Value.QuantityAfter.ShouldBe(Quantity.Zero);
    }

    [Fact]
    public void Apply_PositiveAdjustmentFromNegative_CanReachZero()
    {
        var item = ItemWithStock(1m);
        item.Apply(StockMovementType.Sale, new Quantity(-5m), Cost, Source("sale"), TestData.UserId, null, true, TestData.Now);
        item.Apply(StockMovementType.Adjustment, new Quantity(4m), Cost, StockMovementSource.None, TestData.UserId, "counted", true, TestData.Now)
            .Value.QuantityAfter.ShouldBe(Quantity.Zero);
    }

    [Fact]
    public void Apply_PurchaseIntoNegativeBalance_Allowed()
    {
        var item = ItemWithStock(1m);
        item.Apply(StockMovementType.Sale, new Quantity(-5m), Cost, Source("sale"), TestData.UserId, null, true, TestData.Now);
        item.Apply(StockMovementType.Purchase, new Quantity(2m), Cost, Source("purchase"), TestData.UserId, null, false, TestData.Now)
            .Value.QuantityAfter.ShouldBe(new Quantity(-2m));
    }

    [Fact]
    public void Apply_Sequence_RunningBalanceMatchesLedgerSum()
    {
        var item = InventoryItem.Create(ProductId, TestData.Now);
        var movements = new List<StockMovement>
        {
            item.Apply(StockMovementType.InitialStock, new Quantity(10m), Cost, StockMovementSource.None, TestData.UserId, null, false, TestData.Now).Value,
            item.Apply(StockMovementType.Sale, new Quantity(-2.5m), Cost, Source("sale"), TestData.UserId, null, false, TestData.Now).Value,
            item.Apply(StockMovementType.Damage, new Quantity(-0.5m), Cost, StockMovementSource.None, TestData.UserId, "spilled", false, TestData.Now).Value,
            item.Apply(StockMovementType.Purchase, new Quantity(4m), Cost, Source("purchase"), TestData.UserId, null, false, TestData.Now).Value,
        };

        movements.Select(m => m.QuantityAfter.Value).ShouldBe([10m, 7.5m, 7m, 11m]);
        item.QuantityOnHand.Value.ShouldBe(movements.Sum(m => m.QuantityChange.Value));
    }

    [Fact]
    public void Create_StartsAtZero()
    {
        var item = InventoryItem.Create(ProductId, TestData.Now);
        item.ProductId.ShouldBe(ProductId);
        item.QuantityOnHand.ShouldBe(Quantity.Zero);
    }

    [Fact]
    public void RebuildCache_SetsLedgerSumAndReturnsPrevious()
    {
        var item = ItemWithStock(4m);
        item.RebuildCache(new Quantity(3m), TestData.Now.AddHours(1)).ShouldBe(new Quantity(4m));
        item.QuantityOnHand.ShouldBe(new Quantity(3m));
        item.UpdatedAt.ShouldBe(TestData.Now.AddHours(1));
    }

    [Fact]
    public void SourceFactories_EmptyId_Throw()
        => Should.Throw<ArgumentException>(() => StockMovementSource.ForSaleItem(Guid.Empty));

    private static InventoryItem ItemWithStock(decimal quantity)
    {
        var item = InventoryItem.Create(ProductId, TestData.Now);
        item.Apply(StockMovementType.InitialStock, new Quantity(quantity), Cost, StockMovementSource.None, TestData.UserId, null, false, TestData.Now)
            .IsSuccess.ShouldBeTrue();
        return item;
    }

    private static StockMovementSource Source(string kind) => kind switch
    {
        "sale" => StockMovementSource.ForSaleItem(Guid.CreateVersion7()),
        "purchase" => StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()),
        "return" => StockMovementSource.ForReturnItem(Guid.CreateVersion7()),
        _ => StockMovementSource.None,
    };

    private static StockMovementSource SourceFor(StockMovementType type) => type switch
    {
        StockMovementType.Sale => Source("sale"),
        StockMovementType.Purchase => Source("purchase"),
        StockMovementType.Return => Source("return"),
        _ => StockMovementSource.None,
    };

    private static Quantity SignedOne(StockMovementType type)
        => type is StockMovementType.Sale or StockMovementType.Damage ? new Quantity(-1m) : new Quantity(1m);
}
