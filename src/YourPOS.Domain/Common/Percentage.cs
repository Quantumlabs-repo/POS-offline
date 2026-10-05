using System.Globalization;

namespace YourPOS.Domain.Common;

/// <summary>
/// A percentage in [0, 100] with at most <see cref="MaxScale"/> decimal places (DATABASE §2.3: <c>numeric(7,4)</c>,
/// <c>CHECK 0..100</c>), e.g. a tax rate of <c>11.0000</c>.
/// </summary>
public readonly record struct Percentage : IComparable<Percentage>
{
    public const int MaxScale = 4;

    public static readonly Percentage Zero = new(0m);

    public Percentage(decimal value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, $"Percentage must be within 0..100 with at most {MaxScale} decimal places.");
        }

        Value = value;
    }

    public decimal Value { get; }

    public static bool IsValid(decimal value) => value is >= 0m and <= 100m && DecimalScale.FitsScale(value, MaxScale);

    public int CompareTo(Percentage other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
