using YourPOS.Domain.Common;

namespace YourPOS.Domain.Tests.Common;

public sealed class QuantityAndPercentageTests
{
    [Fact]
    public void Quantity_ScaleAboveThree_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() => new Quantity(1.0001m));

    [Fact]
    public void Quantity_SignedValues_Supported()
    {
        var q = new Quantity(-2.125m);
        q.IsNegative.ShouldBeTrue();
        (-q).ShouldBe(new Quantity(2.125m));
        (q + new Quantity(3m)).ShouldBe(new Quantity(0.875m));
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("3.000", true)]
    [InlineData("3.5", false)]
    public void Quantity_IsIntegral_DetectsFractions(string value, bool expected)
        => new Quantity(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).IsIntegral.ShouldBe(expected);

    [Theory]
    [InlineData("0")]
    [InlineData("11.0000")]
    [InlineData("100")]
    [InlineData("12.3456")]
    public void Percentage_Valid_Accepted(string value)
        => Percentage.IsValid(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ShouldBeTrue();

    [Theory]
    [InlineData("-0.0001")]
    [InlineData("100.0001")]
    [InlineData("1.00001")]
    public void Percentage_Invalid_Throws(string value)
        => Should.Throw<ArgumentOutOfRangeException>(() => new Percentage(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
}
