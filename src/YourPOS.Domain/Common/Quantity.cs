using System.Globalization;

namespace YourPOS.Domain.Common;

/// <summary>
/// A signed quantity (ARCHITECTURE §4.2, DATABASE §2.3: <c>numeric(18,3)</c>): at most <see cref="MaxScale"/> decimal
/// places, so weighed goods are supported. Line quantities must be positive and movement quantities are signed;
/// entities enforce those rules.
/// </summary>
public readonly record struct Quantity : IComparable<Quantity>
{
    public const int MaxScale = 3;

    /// <summary>Exclusive bound of <c>numeric(18,3)</c>: 15 integer digits.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    public static readonly Quantity Zero = new(0m);

    public Quantity(decimal value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"Quantity supports at most {MaxScale} decimal places and 15 integer digits.");
        }

        Value = value;
    }

    public decimal Value { get; }

    public bool IsZero => Value == 0m;

    public bool IsNegative => Value < 0m;

    public bool IsPositive => Value > 0m;

    /// <summary>True for whole numbers (required for <c>EACH</c> products).</summary>
    public bool IsIntegral => decimal.Truncate(Value) == Value;

    public static bool IsValid(decimal value) => DecimalScale.FitsScale(value, MaxScale) && Math.Abs(value) < Limit;

    public int CompareTo(Quantity other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

    public static Quantity operator +(Quantity left, Quantity right) => new(left.Value + right.Value);

    public static Quantity operator -(Quantity left, Quantity right) => new(left.Value - right.Value);

    public static Quantity operator -(Quantity value) => new(-value.Value);

    public static bool operator <(Quantity left, Quantity right) => left.Value < right.Value;

    public static bool operator >(Quantity left, Quantity right) => left.Value > right.Value;

    public static bool operator <=(Quantity left, Quantity right) => left.Value <= right.Value;

    public static bool operator >=(Quantity left, Quantity right) => left.Value >= right.Value;
}
