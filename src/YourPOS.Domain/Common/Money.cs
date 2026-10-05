using System.Globalization;

namespace YourPOS.Domain.Common;

/// <summary>
/// An amount in the store's single currency (ARCHITECTURE §4.2, DATABASE §2.3: <c>numeric(19,4)</c>).
/// Exact <see cref="decimal"/> arithmetic, at most <see cref="MaxScale"/> decimal places, signed (differences may be
/// negative; entities enforce their own sign rules). Rounding is explicit only, through <see cref="Round(int)"/>.
/// The currency itself lives in the currency settings, not here.
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    /// <summary>Decimal places the column holds (unit costs need 4; persisted document amounts use 0–3).</summary>
    public const int MaxScale = 4;

    /// <summary>Largest supported currency minor units (0–3).</summary>
    public const int MaxMinorUnits = 3;

    /// <summary>Exclusive bound of <c>numeric(19,4)</c>: 15 integer digits.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    public static readonly Money Zero = new(0m);

    public Money(decimal amount)
    {
        if (!IsValid(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, $"Money supports at most {MaxScale} decimal places and 15 integer digits.");
        }

        Amount = amount;
    }

    public decimal Amount { get; }

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    public bool IsPositive => Amount > 0m;

    /// <summary>True when <paramref name="amount"/> fits <c>numeric(19,4)</c>.</summary>
    public static bool IsValid(decimal amount) => DecimalScale.FitsScale(amount, MaxScale) && Math.Abs(amount) < Limit;

    /// <summary>Rounds to the currency's minor units (0–3) with <see cref="MidpointRounding.AwayFromZero"/> (ARCHITECTURE §4.3).</summary>
    public Money Round(int minorUnits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minorUnits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minorUnits, MaxMinorUnits);
        return new Money(decimal.Round(Amount, minorUnits, MidpointRounding.AwayFromZero));
    }

    /// <summary>True when the amount has no digits beyond <paramref name="minorUnits"/> places.</summary>
    public bool IsRoundedTo(int minorUnits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minorUnits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minorUnits, MaxScale);
        return DecimalScale.FitsScale(Amount, minorUnits);
    }

    public static Money Sum(IEnumerable<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var total = 0m;
        foreach (var value in values)
        {
            total += value.Amount;
        }

        return new Money(total);
    }

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

    public override string ToString() => Amount.ToString(CultureInfo.InvariantCulture);

    public static Money operator +(Money left, Money right) => new(left.Amount + right.Amount);

    public static Money operator -(Money left, Money right) => new(left.Amount - right.Amount);

    public static Money operator -(Money value) => new(-value.Amount);

    public static bool operator <(Money left, Money right) => left.Amount < right.Amount;

    public static bool operator >(Money left, Money right) => left.Amount > right.Amount;

    public static bool operator <=(Money left, Money right) => left.Amount <= right.Amount;

    public static bool operator >=(Money left, Money right) => left.Amount >= right.Amount;
}
