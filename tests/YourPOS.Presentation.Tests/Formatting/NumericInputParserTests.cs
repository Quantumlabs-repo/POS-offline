using YourPOS.Presentation.Formatting;

namespace YourPOS.Presentation.Tests.Formatting;

public sealed class NumericInputParserTests
{
    private static readonly CurrencyFormat Dot = CurrencyFormat.Neutral;
    private static readonly CurrencyFormat Comma = new("EUR", "€", CurrencySymbolPosition.Suffix, 2, ",", ".");

    [Theory]
    [InlineData("12.5", "12.5")]
    [InlineData("1,234.50", "1234.5")]
    [InlineData(" 1 234.5 ", "1234.5")]
    [InlineData("0.50", "0.5")]
    [InlineData("1.500", "1.5")]
    [InlineData("7", "7")]
    [InlineData(".5", "0.5")]
    public void TryParse_DotFormat_Accepts(string text, string expected)
        => Parse(text, 2, Dot).ShouldBe((true, decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), NumericInputError.None));

    [Theory]
    [InlineData("12,5", "12.5")]
    [InlineData("1.234,5", "1234.5")]
    public void TryParse_CommaFormat_AcceptsFormatDecimalSeparator(string text, string expected)
        => Parse(text, 2, Comma).ShouldBe((true, decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), NumericInputError.None));

    [Fact]
    public void TryParse_AcceptsDotAsDecimal_WhenFormatUsesAnotherSeparatorAndDoesNotGroupWithDot()
        => Parse("12.5", 2, Comma with { GroupSeparator = " " }).Value.ShouldBe(12.5m);

    [Theory]
    [InlineData("١٢٣٫٤٥", "123.45")]
    [InlineData("۱۲۳.۴", "123.4")]
    [InlineData("١٬٢٣٤", "1234")]
    public void TryParse_NormalizesArabicIndicDigitsAndSeparators(string text, string expected)
        => Parse(text, 2, Dot).Value.ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("1.234", 2)]
    [InlineData("0.001", 0)]
    public void TryParse_TooManyDecimals_IsRejectedNotRounded(string text, int maxDecimals)
        => Parse(text, maxDecimals, Dot).ShouldBe((false, 0m, NumericInputError.TooManyDecimals));

    [Theory]
    [InlineData("12a")]
    [InlineData("1.2.3")]
    [InlineData("$5")]
    [InlineData("-5")]
    [InlineData(".")]
    [InlineData("5-")]
    public void TryParse_InvalidCharacters(string text)
        => Parse(text, 2, Dot).ShouldBe((false, 0m, NumericInputError.InvalidCharacters));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParse_Empty(string text) => Parse(text, 2, Dot).Error.ShouldBe(NumericInputError.Empty);

    [Fact]
    public void TryParse_Overflow_IsOutOfRange()
        => Parse("99999999999999999999999999999999", 2, Dot).Error.ShouldBe(NumericInputError.OutOfRange);

    [Theory]
    [InlineData("-5.25", "-5.25")]
    [InlineData("−5", "-5")]
    [InlineData("-0", "0")]
    public void TryParse_Negative_WhenAllowed(string text, string expected)
    {
        NumericInputParser.TryParse(text, 2, Dot, allowNegative: true, out var value, out var error).ShouldBeTrue();
        value.ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
        error.ShouldBe(NumericInputError.None);
    }

    [Fact]
    public void IsAllowedCharacter_FiltersInput()
    {
        NumericInputParser.IsAllowedCharacter('5', Dot, allowNegative: false).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter('٥', Dot, allowNegative: false).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter('.', Dot, allowNegative: false).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter(',', Comma, allowNegative: false).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter('٫', Dot, allowNegative: false).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter('a', Dot, allowNegative: false).ShouldBeFalse();
        NumericInputParser.IsAllowedCharacter('-', Dot, allowNegative: false).ShouldBeFalse();
        NumericInputParser.IsAllowedCharacter('-', Dot, allowNegative: true).ShouldBeTrue();
        NumericInputParser.IsAllowedCharacter('−', Dot, allowNegative: true).ShouldBeTrue();
    }

    [Fact]
    public void NormalizeDigits_MapsBothArabicDigitSets()
    {
        NumericInputParser.NormalizeDigits("٠١٢٣٤٥٦٧٨٩").ShouldBe("0123456789");
        NumericInputParser.NormalizeDigits("۰۱۲۳۴۵۶۷۸۹").ShouldBe("0123456789");
        NumericInputParser.NormalizeDigits("abc").ShouldBe("abc");
    }

    private static (bool Ok, decimal Value, NumericInputError Error) Parse(string text, int maxDecimals, CurrencyFormat format)
    {
        var ok = NumericInputParser.TryParse(text, maxDecimals, format, out var value, out var error);
        return (ok, value, error);
    }
}
