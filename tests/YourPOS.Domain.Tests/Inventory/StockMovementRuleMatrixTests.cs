using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Domain.Tests.Inventory;

/// <summary>
/// Exhaustive sign (<c>ck_stock_movements_sign</c>), source (<c>ck_stock_movements_source</c>) and D3 negative-stock
/// matrices for <see cref="InventoryItem.Apply"/>, complementing the scenario tests in <see cref="InventoryItemApplyTests"/>.
/// </summary>
public sealed class StockMovementRuleMatrixTests
{
    private static readonly Money Cost = new(1.25m);

    /// <summary>All six types × {+1, −1, 0}: whether the sign is valid.</summary>
    public static TheoryData<StockMovementType, int, bool> SignMatrix => new()
    {
        { StockMovementType.Purchase, 1, true },
        { StockMovementType.Purchase, -1, false },
        { StockMovementType.Purchase, 0, false },
        { StockMovementType.Return, 1, true },
        { StockMovementType.Return, -1, false },
        { StockMovementType.Return, 0, false },
        { StockMovementType.InitialStock, 1, true },
        { StockMovementType.InitialStock, -1, false },
        { StockMovementType.InitialStock, 0, false },
        { StockMovementType.Sale, 1, false },
        { StockMovementType.Sale, -1, true },
        { StockMovementType.Sale, 0, false },
        { StockMovementType.Damage, 1, false },
        { StockMovementType.Damage, -1, true },
        { StockMovementType.Damage, 0, false },
        { StockMovementType.Adjustment, 1, true },
        { StockMovementType.Adjustment, -1, true },
        { StockMovementType.Adjustment, 0, false },
    };

    /// <summary>All six types × four source kinds: only the matching source is accepted.</summary>
    public static TheoryData<StockMovementType, string, bool> SourceMatrix
    {
        get
        {
            var data = new TheoryData<StockMovementType, string, bool>();
            foreach (var type in Enum.GetValues<StockMovementType>())
            {
                foreach (var kind in new[] { "none", "sale", "purchase", "return" })
                {
                    data.Add(type, kind, kind == ExpectedSource(type));
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SignMatrix))]
    public void Apply_SignMatrix(StockMovementType type, int sign, bool valid)
    {
        var item = ItemWithStock(5m);
        Func<DomainResult<StockMovement>> apply = () =>
            item.Apply(type, new Quantity(sign * 2m), Cost, SourceFor(type), TestData.UserId, "reason", true, TestData.Now);

        if (valid)
        {
            apply().IsSuccess.ShouldBeTrue();
            item.QuantityOnHand.ShouldBe(new Quantity(5m + (sign * 2m)));
        }
        else
        {
            Should.Throw<ArgumentOutOfRangeException>(apply);
            item.QuantityOnHand.ShouldBe(new Quantity(5m));
        }
    }

    [Theory]
    [MemberData(nameof(SourceMatrix))]
    public void Apply_SourceMatrix(StockMovementType type, string sourceKind, bool valid)
    {
        var item = ItemWithStock(5m);
        var quantity = type is StockMovementType.Sale or StockMovementType.Damage ? new Quantity(-1m) : new Quantity(1m);
        Func<DomainResult<StockMovement>> apply = () =>
            item.Apply(type, quantity, Cost, Source(sourceKind), TestData.UserId, "reason", true, TestData.Now);

        if (valid)
        {
            apply().IsSuccess.ShouldBeTrue();
        }
        else
        {
            Should.Throw<ArgumentException>(apply);
            item.QuantityOnHand.ShouldBe(new Quantity(5m));
        }
    }

    [Fact]
    public void Apply_UndefinedType_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            ItemWithStock(5m).Apply((StockMovementType)99, new Quantity(1m), Cost, StockMovementSource.None, TestData.UserId, "x", true, TestData.Now));

    /// <summary>
    /// D3: start balance, type, signed quantity, allowNegativeSale, expected success. SALE obeys the flag; a reducing
    /// ADJUSTMENT/DAMAGE never ends below zero; a positive ADJUSTMENT toward zero is allowed; costed postings ignore D3.
    /// </summary>
    public static TheoryData<decimal, StockMovementType, decimal, bool, bool> NegativeStockCases => new()
    {
        // SALE governed by the flag, including from an already negative balance.
        { 0m, StockMovementType.Sale, -1m, true, true },
        { 0m, StockMovementType.Sale, -1m, false, false },
        { -2m, StockMovementType.Sale, -1m, true, true },
        { -2m, StockMovementType.Sale, -1m, false, false },
        { 0.5m, StockMovementType.Sale, -0.5m, false, true },
        { 0.5m, StockMovementType.Sale, -0.501m, false, false },

        // Reducing ADJUSTMENT / DAMAGE never below zero, whatever the flag.
        { 2m, StockMovementType.Adjustment, -2m, false, true },
        { 2m, StockMovementType.Adjustment, -2.001m, false, false },
        { 2m, StockMovementType.Adjustment, -2.001m, true, false },
        { 2m, StockMovementType.Damage, -2m, false, true },
        { 2m, StockMovementType.Damage, -3m, false, false },
        { 2m, StockMovementType.Damage, -3m, true, false },
        { -5m, StockMovementType.Damage, -1m, true, false },
        { -5m, StockMovementType.Adjustment, -1m, true, false },
        { -5m, StockMovementType.Adjustment, -1m, false, false },

        // Positive ADJUSTMENT from a negative balance toward (or past) zero, whatever the flag.
        { -5m, StockMovementType.Adjustment, 2m, false, true },
        { -5m, StockMovementType.Adjustment, 2m, true, true },
        { -5m, StockMovementType.Adjustment, 5m, false, true },
        { -5m, StockMovementType.Adjustment, 7m, false, true },

        // Costed postings may leave a negative balance still negative.
        { -5m, StockMovementType.Purchase, 2m, false, true },
        { -5m, StockMovementType.Return, 1m, false, true },
    };

    [Theory]
    [MemberData(nameof(NegativeStockCases))]
    public void Apply_NegativeStockPolicyD3(decimal start, StockMovementType type, decimal quantity, bool allowNegativeSale, bool succeeds)
    {
        var item = ItemWithStock(start);

        var result = item.Apply(type, new Quantity(quantity), Cost, SourceFor(type), TestData.UserId, "counted", allowNegativeSale, TestData.Now);

        if (succeeds)
        {
            result.IsSuccess.ShouldBeTrue();
            result.Value.QuantityAfter.ShouldBe(new Quantity(start + quantity));
            item.QuantityOnHand.ShouldBe(new Quantity(start + quantity));
        }
        else
        {
            result.Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
            result.Error.Args!["productId"].ShouldBe(item.ProductId);
            result.Error.Args["quantityOnHand"].ShouldBe(start);
            result.Error.Args["quantityChange"].ShouldBe(quantity);
            item.QuantityOnHand.ShouldBe(new Quantity(start));
        }
    }

    private static string ExpectedSource(StockMovementType type) => type switch
    {
        StockMovementType.Sale => "sale",
        StockMovementType.Purchase => "purchase",
        StockMovementType.Return => "return",
        _ => "none",
    };

    /// <summary>A product row at <paramref name="quantity"/> (reached through INITIAL_STOCK, then a SALE when negative).</summary>
    private static InventoryItem ItemWithStock(decimal quantity)
    {
        var item = InventoryItem.Create(Guid.CreateVersion7(), TestData.Now);
        if (quantity > 0m)
        {
            item.Apply(StockMovementType.InitialStock, new Quantity(quantity), Cost, StockMovementSource.None, TestData.UserId, null, false, TestData.Now)
                .IsSuccess.ShouldBeTrue();
        }
        else if (quantity < 0m)
        {
            item.Apply(StockMovementType.Sale, new Quantity(quantity), Cost, Source("sale"), TestData.UserId, null, true, TestData.Now)
                .IsSuccess.ShouldBeTrue();
        }

        item.QuantityOnHand.ShouldBe(new Quantity(quantity));
        return item;
    }

    private static StockMovementSource Source(string kind) => kind switch
    {
        "sale" => StockMovementSource.ForSaleItem(Guid.CreateVersion7()),
        "purchase" => StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()),
        "return" => StockMovementSource.ForReturnItem(Guid.CreateVersion7()),
        _ => StockMovementSource.None,
    };

    private static StockMovementSource SourceFor(StockMovementType type) => Source(ExpectedSource(type));
}
