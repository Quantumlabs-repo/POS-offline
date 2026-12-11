using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Domain.Tests.Inventory;

/// <summary>U7 / ADR-011 moving weighted-average cost (ARCHITECTURE §3.2, DATABASE §7.5).</summary>
public sealed class WeightedAverageCostPolicyTests
{
    /// <summary>currentAverage, onHandBefore, quantity, unitCost, expected new average.</summary>
    public static TheoryData<decimal, decimal, decimal, decimal, decimal> FoldCases => new()
    {
        // The owner's example: 10 × $10 on hand, receive 10 × $14 → $12.
        { 10m, 10m, 10m, 14m, 12m },
        // Exact quarter, no rounding needed.
        { 1m, 3m, 1m, 2m, 1.25m },
        { 1m, 3m, 3m, 2m, 1.5m },
        // True repeating quotients: 0.666… rounds up, 0.333… rounds down.
        { 0m, 1m, 2m, 1m, 0.6667m },
        { 0m, 2m, 1m, 1m, 0.3333m },
        { 10m, 1m, 2m, 0m, 3.3333m },
        // Receiving at the current average leaves it unchanged.
        { 7.1234m, 5m, 3m, 7.1234m, 7.1234m },
        // Free goods (cost 0) dilute the average.
        { 8m, 3m, 1m, 0m, 6m },
        // Fractional (kg, 3 decimals): (1.5 × 4 + 0.25 × 6) / 1.75 = 4.285714… → 4.2857.
        { 4m, 1.5m, 0.25m, 6m, 4.2857m },
        // (0.333 × 3 + 0.667 × 3.0003) / 1 = 3.0002001 → 3.0002.
        { 3m, 0.333m, 0.667m, 3.0003m, 3.0002m },
        // (0.001 × 9999.9999 + 0.002 × 0) / 0.003 = 3333.3333 exactly.
        { 9999.9999m, 0.001m, 0.002m, 0m, 3333.3333m },
    };

    /// <summary>Exact quotient ends in 5 at the 5th decimal: AwayFromZero rounds up where banker's rounding would not.</summary>
    public static TheoryData<decimal, decimal, decimal, decimal, decimal> MidpointCases => new()
    {
        // (1 × 0.0001 + 1 × 0) / 2 = 0.00005 → 0.0001 (banker's: 0.0000).
        { 0.0001m, 1m, 1m, 0m, 0.0001m },
        // (1 × 0.0005 + 1 × 0) / 2 = 0.00025 → 0.0003 (banker's: 0.0002).
        { 0.0005m, 1m, 1m, 0m, 0.0003m },
        // (1 × 2.0001 + 1 × 2) / 2 = 2.00005 → 2.0001 (banker's: 2.0000).
        { 2.0001m, 1m, 1m, 2m, 2.0001m },
        // (3 × 0.0001 + 1 × 0.0003) / 4 = 0.00015 → 0.0002 (both rules agree; guards the direction).
        { 0.0001m, 3m, 1m, 0.0003m, 0.0002m },
    };

    /// <summary>onHandBefore ≤ 0 → new average = incoming cost whatever the old average was.</summary>
    public static TheoryData<decimal, decimal, decimal, decimal> ResetCases => new()
    {
        { 0m, 0m, 5m, 3.25m },
        { 99.9999m, 0m, 1m, 3.25m },
        { 12m, -4m, 10m, 7m },
        { 12m, -4m, 2m, 7m },
        { 12m, -0.001m, 0.5m, 0m },
        { 0m, -100m, 1m, 1234.5678m },
    };

    [Theory]
    [MemberData(nameof(FoldCases))]
    public void Fold_PositiveStock_ReturnsRoundedWeightedAverage(decimal average, decimal onHand, decimal quantity, decimal unitCost, decimal expected)
        => Fold(average, onHand, quantity, unitCost).Amount.ShouldBe(expected);

    [Theory]
    [MemberData(nameof(MidpointCases))]
    public void Fold_MidpointAtFifthDecimal_RoundsAwayFromZero(decimal average, decimal onHand, decimal quantity, decimal unitCost, decimal expected)
        => Fold(average, onHand, quantity, unitCost).Amount.ShouldBe(expected);

    [Theory]
    [MemberData(nameof(ResetCases))]
    public void Fold_ZeroOrNegativeStock_ResetsToIncomingCost(decimal average, decimal onHand, decimal quantity, decimal unitCost)
        => Fold(average, onHand, quantity, unitCost).Amount.ShouldBe(unitCost);

    [Fact]
    public void Fold_OwnerExample_TwoSteps_EndsAtTwelve()
    {
        var afterFirst = WeightedAverageCostPolicy.Fold(Money.Zero, Quantity.Zero, new Quantity(10m), new Money(10m));
        afterFirst.ShouldBe(new Money(10m));

        var afterSecond = WeightedAverageCostPolicy.Fold(afterFirst, new Quantity(10m), new Quantity(10m), new Money(14m));
        afterSecond.ShouldBe(new Money(12.0000m));
    }

    [Fact]
    public void FoldSequence_OwnerExample_EndsAtTwelve()
        => WeightedAverageCostPolicy.FoldSequence(Money.Zero, Quantity.Zero, [Line(10m, 10m), Line(10m, 14m)])
            .ShouldBe(new Money(12m));

    [Fact]
    public void FoldSequence_Empty_ReturnsCurrentAverage()
        => WeightedAverageCostPolicy.FoldSequence(new Money(5.5m), new Quantity(-3m), []).ShouldBe(new Money(5.5m));

    [Fact]
    public void FoldSequence_Null_Throws()
        => Should.Throw<ArgumentNullException>(() => WeightedAverageCostPolicy.FoldSequence(Money.Zero, Quantity.Zero, null!));

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(-5)]
    [InlineData(-3)]
    public void FoldSequence_EqualsStepByStepFolding(int startOnHand)
    {
        (Quantity Quantity, Money UnitCost)[] lines =
        [
            Line(2m, 4m), Line(0.375m, 7.1111m), Line(5m, 8m), Line(1m, 0m), Line(2m, 12.3456m),
        ];
        var average = new Money(10m);
        var onHand = new Quantity(startOnHand);

        var stepAverage = average;
        var stepOnHand = onHand;
        foreach (var (quantity, unitCost) in lines)
        {
            stepAverage = WeightedAverageCostPolicy.Fold(stepAverage, stepOnHand, quantity, unitCost);
            stepOnHand += quantity;
        }

        WeightedAverageCostPolicy.FoldSequence(average, onHand, lines).ShouldBe(stepAverage);
    }

    [Fact]
    public void FoldSequence_ResetMidSequence_DiffersFromNaiveSingleWeightedAverage()
    {
        // Starting at -5 @ 10: line 1 (2 @ 4) resets to 4 (balance -3), line 2 (5 @ 8) resets again to 8 (balance 2),
        // line 3 (2 @ 12) folds: (2 × 8 + 2 × 12) / 4 = 10.
        var average = new Money(10m);
        var onHand = new Quantity(-5m);
        (Quantity Quantity, Money UnitCost)[] lines = [Line(2m, 4m), Line(5m, 8m), Line(2m, 12m)];

        var result = WeightedAverageCostPolicy.FoldSequence(average, onHand, lines);

        result.ShouldBe(new Money(10m));
        var naiveLinesOnly = lines.Sum(l => l.Quantity.Value * l.UnitCost.Amount) / lines.Sum(l => l.Quantity.Value);
        var naiveWithStock = ((onHand.Value * average.Amount) + lines.Sum(l => l.Quantity.Value * l.UnitCost.Amount))
            / (onHand.Value + lines.Sum(l => l.Quantity.Value));
        naiveLinesOnly.ShouldBe(8m);
        naiveWithStock.ShouldBe(5.5m);
        result.Amount.ShouldNotBe(naiveLinesOnly);
        result.Amount.ShouldNotBe(naiveWithStock);
    }

    [Fact]
    public void FoldSequence_RoundsAfterEachLine()
    {
        // 1 @ 0 + 2 @ 1 → 0.6667 (rounded), then 3 @ 0.6667 + 3 @ 0 → 0.33335 → 0.3334.
        // Folding with an unrounded intermediate (0.666…) would give 0.3333.
        WeightedAverageCostPolicy.FoldSequence(Money.Zero, new Quantity(1m), [Line(2m, 1m), Line(3m, 0m)])
            .ShouldBe(new Money(0.3334m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Fold_NonPositiveQuantity_Throws(int quantity)
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            WeightedAverageCostPolicy.Fold(new Money(1m), new Quantity(5m), new Quantity(quantity), new Money(1m)));

    [Fact]
    public void Fold_NegativeUnitCost_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            WeightedAverageCostPolicy.Fold(new Money(1m), new Quantity(5m), new Quantity(1m), new Money(-0.0001m)));

    [Fact]
    public void Fold_NegativeCurrentAverage_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            WeightedAverageCostPolicy.Fold(new Money(-0.0001m), new Quantity(5m), new Quantity(1m), new Money(1m)));

    [Fact]
    public void Fold_NegativeCurrentAverage_ThrowsEvenWhenStockWouldReset()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            WeightedAverageCostPolicy.Fold(new Money(-1m), new Quantity(-5m), new Quantity(1m), new Money(1m)));

    [Fact]
    public void FoldSequence_InvalidLine_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() =>
            WeightedAverageCostPolicy.FoldSequence(Money.Zero, Quantity.Zero, [Line(1m, 1m), Line(-1m, 1m)]));

    [Fact]
    public void Fold_Result_AlwaysHasAtMostFourDecimals()
    {
        decimal[] averages = [0m, 0.0001m, 1.2345m, 9.9999m, 333.3333m];
        decimal[] onHands = [-2.5m, 0m, 0.001m, 0.333m, 1m, 7m, 1000.125m];
        decimal[] quantities = [0.001m, 0.007m, 1m, 3m, 11.111m];
        decimal[] costs = [0m, 0.0001m, 0.3333m, 1m, 2.7183m, 99.9999m];

        foreach (var average in averages)
        {
            foreach (var onHand in onHands)
            {
                foreach (var quantity in quantities)
                {
                    foreach (var cost in costs)
                    {
                        var amount = Fold(average, onHand, quantity, cost).Amount;
                        decimal.Round(amount, WeightedAverageCostPolicy.Scale).ShouldBe(amount);
                        amount.ShouldBeGreaterThanOrEqualTo(0m);
                        if (onHand > 0m)
                        {
                            amount.ShouldBeGreaterThanOrEqualTo(Math.Min(average, cost));
                            amount.ShouldBeLessThanOrEqualTo(Math.Max(average, cost));
                        }
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData("1.23455", "1.2346")]
    [InlineData("1.23454", "1.2345")]
    [InlineData("0.00005", "0.0001")]
    [InlineData("0.00004999", "0.0000")]
    [InlineData("2.5", "2.5")]
    public void Round_FourDecimalsAwayFromZero(string value, string expected)
        => WeightedAverageCostPolicy.Round(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture))
            .Amount.ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    private static Money Fold(decimal average, decimal onHand, decimal quantity, decimal unitCost)
        => WeightedAverageCostPolicy.Fold(new Money(average), new Quantity(onHand), new Quantity(quantity), new Money(unitCost));

    private static (Quantity Quantity, Money UnitCost) Line(decimal quantity, decimal unitCost)
        => (new Quantity(quantity), new Money(unitCost));
}
