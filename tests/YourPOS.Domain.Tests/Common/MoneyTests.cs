using YourPOS.Domain.Common;

namespace YourPOS.Domain.Tests.Common;

public sealed class MoneyTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("12.3456")]
    [InlineData("-5.5")]
    [InlineData("999999999999999.9999")]
    public void Constructor_ValidAmount_StoresAmount(string text)
    {
        var amount = decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        new Money(amount).Amount.ShouldBe(amount);
    }

    [Theory]
    [InlineData("0.00001")]
    [InlineData("1000000000000000")]
    [InlineData("-1000000000000000")]
    public void Constructor_OutOfScaleOrRange_Throws(string text)
    {
        var amount = decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        Should.Throw<ArgumentOutOfRangeException>(() => new Money(amount));
    }

    [Fact]
    public void Constructor_TrailingZerosBeyondScale_Accepted()
        => new Money(1.500000m).ShouldBe(new Money(1.5m));

    [Theory]
    [InlineData("2.345", 2, "2.35")]
    [InlineData("-2.345", 2, "-2.35")]
    [InlineData("2.5", 0, "3")]
    [InlineData("-2.5", 0, "-3")]
    [InlineData("1.0005", 3, "1.001")]
    [InlineData("1.2344", 3, "1.234")]
    public void Round_Midpoint_RoundsAwayFromZero(string value, int minorUnits, string expected)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        new Money(decimal.Parse(value, inv)).Round(minorUnits).ShouldBe(new Money(decimal.Parse(expected, inv)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Round_MinorUnitsOutOfRange_Throws(int minorUnits)
        => Should.Throw<ArgumentOutOfRangeException>(() => new Money(1m).Round(minorUnits));

    [Fact]
    public void IsRoundedTo_ReportsExtraDigits()
    {
        new Money(1.25m).IsRoundedTo(2).ShouldBeTrue();
        new Money(1.255m).IsRoundedTo(2).ShouldBeFalse();
    }

    [Fact]
    public void Operators_AreExact()
    {
        var a = new Money(10.10m);
        var b = new Money(0.2m);
        (a + b).ShouldBe(new Money(10.3m));
        (a - b).ShouldBe(new Money(9.9m));
        (-a).ShouldBe(new Money(-10.1m));
        (a > b).ShouldBeTrue();
        (b <= a).ShouldBeTrue();
        Money.Sum([a, b, b]).ShouldBe(new Money(10.5m));
    }

    [Fact]
    public void Default_IsZero() => default(Money).ShouldBe(Money.Zero);

    [Fact]
    public void ToString_UsesInvariantDigits() => new Money(1234.5m).ToString().ShouldBe("1234.5");
}
