using System.Globalization;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Domain.Tests.Catalog;

/// <summary><see cref="Product.FoldIntoAverageCost"/> (U7) and <see cref="Product.CorrectAverageCost"/> (U14).</summary>
public sealed class ProductCostTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddHours(2);

    [Fact]
    public void FoldIntoAverageCost_FirstReceipt_SetsAverageAndReturnsOldNew()
    {
        var product = NewProduct();

        var change = product.FoldIntoAverageCost(Quantity.Zero, new Quantity(10m), new Money(10m), Later);

        change.OldAverageCost.ShouldBe(Money.Zero);
        change.NewAverageCost.ShouldBe(new Money(10m));
        change.IsChanged.ShouldBeTrue();
        product.AverageCost.ShouldBe(new Money(10m));
        product.UpdatedAt.ShouldBe(Later);
    }

    [Fact]
    public void FoldIntoAverageCost_OwnerExample_TwoReceipts_EndsAtTwelve()
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(10m), new Money(10m), TestData.Now);

        var change = product.FoldIntoAverageCost(new Quantity(10m), new Quantity(10m), new Money(14m), Later);

        change.ShouldBe(new AverageCostChange(new Money(10m), new Money(12m)));
        product.AverageCost.ShouldBe(new Money(12.0000m));
    }

    [Fact]
    public void FoldIntoAverageCost_SameCost_ReportsNoChangeAndDoesNotTouch()
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(4m), new Money(2.5m), TestData.Now);

        var change = product.FoldIntoAverageCost(new Quantity(4m), new Quantity(6m), new Money(2.5m), Later);

        change.IsChanged.ShouldBeFalse();
        change.OldAverageCost.ShouldBe(new Money(2.5m));
        change.NewAverageCost.ShouldBe(new Money(2.5m));
        product.AverageCost.ShouldBe(new Money(2.5m));
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void FoldIntoAverageCost_NegativeStock_ResetsToIncomingCost()
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(1m), new Money(50m), TestData.Now);

        var change = product.FoldIntoAverageCost(new Quantity(-3m), new Quantity(5m), new Money(4.75m), Later);

        change.ShouldBe(new AverageCostChange(new Money(50m), new Money(4.75m)));
        product.AverageCost.ShouldBe(new Money(4.75m));
    }

    [Fact]
    public void FoldIntoAverageCost_NonUtc_ThrowsAndChangesNothing()
    {
        var product = NewProduct();
        Should.Throw<ArgumentException>(() =>
            product.FoldIntoAverageCost(Quantity.Zero, new Quantity(1m), new Money(3m), new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.FromHours(3))));
        product.AverageCost.ShouldBe(Money.Zero);
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void FoldIntoAverageCost_InvalidQuantity_ThrowsAndChangesNothing()
    {
        var product = NewProduct();
        Should.Throw<ArgumentOutOfRangeException>(() =>
            product.FoldIntoAverageCost(Quantity.Zero, new Quantity(-1m), new Money(3m), Later));
        product.AverageCost.ShouldBe(Money.Zero);
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Theory]
    [InlineData("1.23455", "1.2346")]
    [InlineData("1.23454", "1.2345")]
    [InlineData("0.00005", "0.0001")]
    [InlineData("7", "7")]
    [InlineData("0", "0")]
    public void CorrectAverageCost_RoundsToFourDecimalsAwayFromZero(string input, string expected)
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(1m), new Money(3m), TestData.Now);

        var result = product.CorrectAverageCost(Parse(input), Later);

        result.IsSuccess.ShouldBeTrue();
        result.Value.OldAverageCost.ShouldBe(new Money(3m));
        result.Value.NewAverageCost.Amount.ShouldBe(Parse(expected));
        product.AverageCost.Amount.ShouldBe(Parse(expected));
        product.UpdatedAt.ShouldBe(Later);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("3.0000")]
    [InlineData("3.00004")]
    [InlineData("2.99995")]
    public void CorrectAverageCost_SameAfterRounding_ReturnsCostUnchangedAndChangesNothing(string input)
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(1m), new Money(3m), TestData.Now);

        var result = product.CorrectAverageCost(Parse(input), Later);

        result.Error!.Code.ShouldBe(InventoryErrors.CostUnchanged);
        product.AverageCost.ShouldBe(new Money(3m));
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void CorrectAverageCost_ZeroOnNewProduct_ReturnsCostUnchanged()
        => NewProduct().CorrectAverageCost(0m, Later).Error!.Code.ShouldBe(InventoryErrors.CostUnchanged);

    [Theory]
    [InlineData("-0.0001")]
    [InlineData("-0.00001")]
    [InlineData("-5")]
    public void CorrectAverageCost_Negative_ThrowsAndChangesNothing(string input)
    {
        var product = NewProduct();
        Should.Throw<ArgumentOutOfRangeException>(() => product.CorrectAverageCost(Parse(input), Later));
        product.AverageCost.ShouldBe(Money.Zero);
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void CorrectAverageCost_NonUtc_Throws()
        => Should.Throw<ArgumentException>(() =>
            NewProduct().CorrectAverageCost(1m, new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.FromHours(-5))));

    [Fact]
    public void CorrectAverageCost_ThenFold_UsesCorrectedAverage()
    {
        var product = NewProduct();
        product.FoldIntoAverageCost(Quantity.Zero, new Quantity(10m), new Money(10m), TestData.Now);
        product.CorrectAverageCost(6m, TestData.Now);

        product.FoldIntoAverageCost(new Quantity(10m), new Quantity(10m), new Money(14m), Later)
            .ShouldBe(new AverageCostChange(new Money(6m), new Money(10m)));
    }

    private static decimal Parse(string value) => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static Product NewProduct()
        => Product.Create("Rice", null, null, SaleUnit.Kg, new Money(2m), Percentage.Zero, null, TestData.Now);
}
