using YourPOS.Domain.Common;

namespace YourPOS.Domain.Inventory;

/// <summary>
/// The moving weighted-average cost rule (U7, ADR-011, ARCHITECTURE §3.2, DATABASE.md §7.5). Pure: shared by every
/// positive costed posting — <c>INITIAL_STOCK</c> (Phase 5), <c>PURCHASE</c> (Phase 6) and restocked <c>RETURN</c>
/// (Phase 10). <c>SALE</c>, <c>DAMAGE</c> and <c>ADJUSTMENT</c> never change the average.
/// <list type="bullet">
/// <item><c>onHandBefore ≤ 0</c> → the new average is the incoming unit cost (an empty or negative stock level resets it);</item>
/// <item>otherwise <c>(onHandBefore × average + quantity × unitCost) / (onHandBefore + quantity)</c>;</item>
/// <item>rounded to <see cref="Scale"/> decimal places with <see cref="MidpointRounding.AwayFromZero"/>.</item>
/// </list>
/// Several lines of the same product in one command are folded sequentially, in line order (<see cref="FoldSequence"/>).
/// </summary>
public static class WeightedAverageCostPolicy
{
    /// <summary>Decimal places of <c>products.average_cost</c> (<c>numeric(19,4)</c>).</summary>
    public const int Scale = 4;

    /// <summary>The average after receiving <paramref name="quantity"/> units at <paramref name="unitCost"/>.</summary>
    /// <param name="currentAverage">The product's average before this posting (≥ 0).</param>
    /// <param name="onHandBefore">The locked <c>quantity_on_hand</c> before this posting (may be negative).</param>
    /// <param name="quantity">The incoming quantity (&gt; 0).</param>
    /// <param name="unitCost">The posting's cost basis (≥ 0).</param>
    public static Money Fold(Money currentAverage, Quantity onHandBefore, Quantity quantity, Money unitCost)
    {
        if (currentAverage.IsNegative)
        {
            throw new ArgumentOutOfRangeException(nameof(currentAverage), currentAverage, "Average cost must not be negative.");
        }

        if (!quantity.IsPositive)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Only a positive incoming quantity is folded into the average.");
        }

        if (unitCost.IsNegative)
        {
            throw new ArgumentOutOfRangeException(nameof(unitCost), unitCost, "Unit cost must not be negative.");
        }

        if (onHandBefore.Value <= 0m)
        {
            return Round(unitCost.Amount);
        }

        var weighted = (onHandBefore.Value * currentAverage.Amount) + (quantity.Value * unitCost.Amount);
        return Round(weighted / (onHandBefore.Value + quantity.Value));
    }

    /// <summary>
    /// Folds several incoming lines of ONE product in order, each starting from the balance the previous line left
    /// (the stock grows by each line's quantity). Returns the final average.
    /// </summary>
    public static Money FoldSequence(Money currentAverage, Quantity onHandBefore, IEnumerable<(Quantity Quantity, Money UnitCost)> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var average = currentAverage;
        var onHand = onHandBefore;
        foreach (var (quantity, unitCost) in lines)
        {
            average = Fold(average, onHand, quantity, unitCost);
            onHand += quantity;
        }

        return average;
    }

    /// <summary>Rounds to <see cref="Scale"/> places, midpoint away from zero (U7).</summary>
    public static Money Round(decimal value) => new(decimal.Round(value, Scale, MidpointRounding.AwayFromZero));
}
