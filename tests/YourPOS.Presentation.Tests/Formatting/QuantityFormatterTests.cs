using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Formatting;

public sealed class QuantityFormatterTests
{
    private static readonly IFormatProvider Arabic = FormattingCultureFactory.Create("ar");

    [Theory]
    [InlineData("1.25", 3, "1.250")]
    [InlineData("7", 0, "7")]
    [InlineData("1234.5", 1, "1,234.5")]
    [InlineData("0.0005", 3, "0.001")]
    [InlineData("-2", 0, "−2")]
    public void Format_FixedDecimals_WesternDigits(string quantity, int decimals, string expected)
        => QuantityFormatter.Format(decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), decimals, Arabic)
            .ShouldBe(expected);
}
