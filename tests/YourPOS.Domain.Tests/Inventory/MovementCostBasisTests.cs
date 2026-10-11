using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Domain.Tests.Inventory;

/// <summary>
/// Cost basis and average-cost effect per movement type (ARCHITECTURE §3.2 table), composed from the Domain pieces the
/// way <c>StockPostingSession</c> does: read the balance before, <see cref="InventoryItem.Apply"/> with the cost basis
/// (the entered/line cost for costed postings, the current average otherwise), then fold costed postings only.
/// </summary>
public sealed class MovementCostBasisTests
{
    [Fact]
    public void InitialStock_FromZero_SetsAverageToEnteredCost()
    {
        var (product, item) = NewProductAndItem();

        var (movement, change) = Post(product, item, StockMovementType.InitialStock, 12m, new Money(3.4567m), StockMovementSource.None);

        movement.UnitCost.ShouldBe(new Money(3.4567m));
        movement.QuantityAfter.ShouldBe(new Quantity(12m));
        change.ShouldBe(new AverageCostChange(Money.Zero, new Money(3.4567m)));
        product.AverageCost.ShouldBe(new Money(3.4567m));
    }

    [Fact]
    public void InitialStock_AtZeroCost_LeavesAverageZeroAndUnchanged()
    {
        var (product, item) = NewProductAndItem();

        var (movement, change) = Post(product, item, StockMovementType.InitialStock, 5m, Money.Zero, StockMovementSource.None);

        movement.UnitCost.ShouldBe(Money.Zero);
        change.IsChanged.ShouldBeFalse();
        product.AverageCost.ShouldBe(Money.Zero);
    }

    [Fact]
    public void Purchase_FoldsLineCostIntoAverage()
    {
        var (product, item) = Stocked(10m, 10m);

        var (movement, change) = Post(product, item, StockMovementType.Purchase, 10m, new Money(14m), StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()));

        movement.UnitCost.ShouldBe(new Money(14m));
        change.ShouldBe(new AverageCostChange(new Money(10m), new Money(12m)));
        product.AverageCost.ShouldBe(new Money(12m));
    }

    [Fact]
    public void Return_FoldsOriginalSaleLineCostIntoAverage()
    {
        var (product, item) = Stocked(3m, 2m);

        var (movement, change) = Post(product, item, StockMovementType.Return, 1m, new Money(6m), StockMovementSource.ForReturnItem(Guid.CreateVersion7()));

        movement.UnitCost.ShouldBe(new Money(6m));
        change.ShouldBe(new AverageCostChange(new Money(2m), new Money(3m)));
    }

    [Fact]
    public void Purchase_IntoNegativeStock_ResetsAverageToLineCost()
    {
        var (product, item) = Stocked(1m, 10m);
        Post(product, item, StockMovementType.Sale, -4m, null, StockMovementSource.ForSaleItem(Guid.CreateVersion7()), allowNegativeSale: true);
        item.QuantityOnHand.ShouldBe(new Quantity(-3m));

        var (movement, change) = Post(product, item, StockMovementType.Purchase, 5m, new Money(7m), StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()));

        movement.QuantityAfter.ShouldBe(new Quantity(2m));
        change.ShouldBe(new AverageCostChange(new Money(10m), new Money(7m)));
    }

    public static TheoryData<StockMovementType, decimal, string> NonCostedPostings => new()
    {
        { StockMovementType.Adjustment, 4m, "none" },
        { StockMovementType.Adjustment, -4m, "none" },
        { StockMovementType.Damage, -2m, "none" },
        { StockMovementType.Sale, -3m, "sale" },
        { StockMovementType.Sale, -25m, "sale" },
    };

    [Theory]
    [MemberData(nameof(NonCostedPostings))]
    public void NonCostedPosting_StoresCurrentAverageAsCostBasis_AndLeavesAverageUnchanged(StockMovementType type, decimal quantity, string source)
    {
        var (product, item) = Stocked(10m, 2.3457m);
        var updatedAt = product.UpdatedAt;

        var (movement, change) = Post(product, item, type, quantity, null, Source(source), allowNegativeSale: true);

        movement.UnitCost.ShouldBe(new Money(2.3457m));
        movement.QuantityAfter.ShouldBe(new Quantity(10m + quantity));
        change.IsChanged.ShouldBeFalse();
        product.AverageCost.ShouldBe(new Money(2.3457m));
        product.UpdatedAt.ShouldBe(updatedAt);
    }

    [Fact]
    public void PositiveAdjustment_FoldedAtCurrentAverage_WouldBeANoOp()
    {
        // ARCHITECTURE §3.2: a positive ADJUSTMENT is not folded because folding at the current average changes nothing.
        WeightedAverageCostPolicy.Fold(new Money(2.3457m), new Quantity(10m), new Quantity(4m), new Money(2.3457m))
            .ShouldBe(new Money(2.3457m));
    }

    [Fact]
    public void FailedPosting_DoesNotFoldOrChangeStock()
    {
        var (product, item) = Stocked(1m, 5m);

        var before = item.QuantityOnHand;
        var applied = item.Apply(StockMovementType.Damage, new Quantity(-2m), product.AverageCost, StockMovementSource.None, TestData.UserId, "broken", true, TestData.Now);

        applied.Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        item.QuantityOnHand.ShouldBe(before);
        product.AverageCost.ShouldBe(new Money(5m));
    }

    [Fact]
    public void LedgerSequence_AverageFollowsCostedPostingsOnly()
    {
        var (product, item) = NewProductAndItem();
        var purchase = () => StockMovementSource.ForPurchaseItem(Guid.CreateVersion7());
        var sale = () => StockMovementSource.ForSaleItem(Guid.CreateVersion7());

        Post(product, item, StockMovementType.InitialStock, 10m, new Money(10m), StockMovementSource.None);
        product.AverageCost.ShouldBe(new Money(10m));

        Post(product, item, StockMovementType.Sale, -4m, null, sale()).Movement.UnitCost.ShouldBe(new Money(10m));
        Post(product, item, StockMovementType.Purchase, 6m, new Money(13m), purchase()); // (6×10 + 6×13)/12 = 11.5
        product.AverageCost.ShouldBe(new Money(11.5m));

        Post(product, item, StockMovementType.Damage, -2m, null, StockMovementSource.None).Movement.UnitCost.ShouldBe(new Money(11.5m));
        Post(product, item, StockMovementType.Adjustment, 1m, null, StockMovementSource.None).Movement.UnitCost.ShouldBe(new Money(11.5m));
        product.AverageCost.ShouldBe(new Money(11.5m));

        Post(product, item, StockMovementType.Purchase, 2m, new Money(0m), purchase()); // (11×11.5 + 0)/13 = 9.730769… → 9.7308
        product.AverageCost.ShouldBe(new Money(9.7308m));
        item.QuantityOnHand.ShouldBe(new Quantity(13m));
    }

    [Fact]
    public void SeveralLinesOfOneProduct_PostedInOrder_MatchFoldSequence()
    {
        var (product, item) = Stocked(-2m, 9m, allowNegativeStart: true);
        (decimal Quantity, decimal Cost)[] lines = [(1m, 4m), (3m, 5m), (0.5m, 8.25m)];
        var expected = WeightedAverageCostPolicy.FoldSequence(
            product.AverageCost,
            item.QuantityOnHand,
            lines.Select(l => (new Quantity(l.Quantity), new Money(l.Cost))));

        foreach (var (quantity, cost) in lines)
        {
            Post(product, item, StockMovementType.Purchase, quantity, new Money(cost), StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()));
        }

        // -2 → reset 4 (bal -1) → reset 5 (bal 2) → (2×5 + 0.5×8.25)/2.5 = 5.65.
        product.AverageCost.ShouldBe(expected);
        product.AverageCost.ShouldBe(new Money(5.65m));
    }

    /// <summary>The StockPostingSession composition at Domain level.</summary>
    private static (StockMovement Movement, AverageCostChange Change) Post(
        Product product,
        InventoryItem item,
        StockMovementType type,
        decimal signedQuantity,
        Money? unitCost,
        StockMovementSource source,
        bool allowNegativeSale = false)
    {
        var costed = type is StockMovementType.InitialStock or StockMovementType.Purchase or StockMovementType.Return;
        (unitCost is not null).ShouldBe(costed);
        var costBasis = unitCost ?? product.AverageCost;
        var before = item.QuantityOnHand;
        var quantity = new Quantity(signedQuantity);
        var reason = type is StockMovementType.Adjustment or StockMovementType.Damage ? "counted" : null;

        var applied = item.Apply(type, quantity, costBasis, source, TestData.UserId, reason, allowNegativeSale, TestData.Now);
        applied.IsSuccess.ShouldBeTrue();

        var change = costed
            ? product.FoldIntoAverageCost(before, quantity, costBasis, TestData.Now)
            : new AverageCostChange(product.AverageCost, product.AverageCost);
        return (applied.Value, change);
    }

    private static (Product Product, InventoryItem Item) NewProductAndItem()
    {
        var product = Product.Create("Sugar", null, null, SaleUnit.Kg, new Money(3m), Percentage.Zero, null, TestData.Now);
        return (product, InventoryItem.Create(product.Id, TestData.Now));
    }

    private static (Product Product, InventoryItem Item) Stocked(decimal quantity, decimal average, bool allowNegativeStart = false)
    {
        var (product, item) = NewProductAndItem();
        if (allowNegativeStart && quantity < 0m)
        {
            Post(product, item, StockMovementType.InitialStock, 1m, new Money(average), StockMovementSource.None);
            Post(product, item, StockMovementType.Sale, quantity - 1m, null, StockMovementSource.ForSaleItem(Guid.CreateVersion7()), allowNegativeSale: true);
        }
        else
        {
            Post(product, item, StockMovementType.InitialStock, quantity, new Money(average), StockMovementSource.None);
        }

        item.QuantityOnHand.ShouldBe(new Quantity(quantity));
        product.AverageCost.ShouldBe(new Money(average));
        return (product, item);
    }

    private static StockMovementSource Source(string kind) => kind switch
    {
        "sale" => StockMovementSource.ForSaleItem(Guid.CreateVersion7()),
        "purchase" => StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()),
        "return" => StockMovementSource.ForReturnItem(Guid.CreateVersion7()),
        _ => StockMovementSource.None,
    };
}
