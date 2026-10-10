using YourPOS.Presentation.Formatting;

namespace YourPOS.Presentation.Tests.Formatting;

public sealed class MoneyFormatterTests
{
    private const char Minus = '−';
    private const char Nbsp = ' ';

    private static readonly CurrencyFormat Usd = new("USD", "$", CurrencySymbolPosition.Prefix, 2, ".", ",");
    private static readonly CurrencyFormat Lbp = new("LBP", "ل.ل.", CurrencySymbolPosition.Suffix, 0, ".", ",");
    private static readonly CurrencyFormat Kwd = new("KWD", "KD", CurrencySymbolPosition.Prefix, 3, ".", ",");
    private static readonly CurrencyFormat Eur = new("EUR", "€", CurrencySymbolPosition.Suffix, 2, ",", ".");

    [Fact]
    public void Format_PrefixSingleCharSymbol_AttachesDirectly() => MoneyFormatter.Format(1.5m, Usd).ShouldBe("$1.50");

    [Fact]
    public void Format_SuffixSymbol_UsesNoBreakSpace_AndZeroMinorUnits()
        => MoneyFormatter.Format(150000m, Lbp).ShouldBe($"150,000{Nbsp}ل.ل.");

    [Fact]
    public void Format_MultiCharPrefix_UsesNoBreakSpace_AndThreeMinorUnits()
        => MoneyFormatter.Format(1234.5m, Kwd).ShouldBe($"KD{Nbsp}1,234.500");

    [Fact]
    public void Format_CustomSeparators_AreUsed() => MoneyFormatter.Format(1234567.8m, Eur).ShouldBe($"1.234.567,80{Nbsp}€");

    [Fact]
    public void Format_NegativePrefix_MinusLeftOfSymbol() => MoneyFormatter.Format(-1.5m, Usd).ShouldBe($"{Minus}$1.50");

    [Fact]
    public void Format_NegativeSuffix_MinusLeftOfDigits()
        => MoneyFormatter.Format(-1.5m, Usd with { Symbol = "ل.ل.", SymbolPosition = CurrencySymbolPosition.Suffix })
            .ShouldBe($"{Minus}1.50{Nbsp}ل.ل.");

    [Fact]
    public void Format_NeverUsesHyphenMinus() => MoneyFormatter.Format(-1234m, Lbp).ShouldNotContain("-");

    [Fact]
    public void Format_EightIntegerDigits_AreGrouped()
        => MoneyFormatter.Format(12345678.9m, Usd).ShouldBe("$12,345,678.90");

    [Theory]
    [InlineData("0.005", "$0.01")]
    [InlineData("0.015", "$0.02")]
    [InlineData("2.345", "$2.35")]
    [InlineData("-2.345", "−$2.35")]
    [InlineData("0.004", "$0.00")]
    [InlineData("-0.004", "$0.00")]
    public void Format_RoundsAwayFromZero_ForDisplay(string amount, string expected)
        => MoneyFormatter.Format(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Usd).ShouldBe(expected);

    [Fact]
    public void Format_ExplicitDecimals_OverrideMinorUnits()
    {
        MoneyFormatter.Format(1.23456m, Usd, decimals: 4).ShouldBe("$1.2346");
        MoneyFormatter.Format(1999.6m, Usd, decimals: 0).ShouldBe("$2,000");
    }

    [Fact]
    public void Format_WithoutSymbol_PrintsNumberOnly()
    {
        MoneyFormatter.Format(-1234.5m, Usd, includeSymbol: false).ShouldBe($"{Minus}1,234.50");
        MoneyFormatter.Format(1234.5m, CurrencyFormat.Neutral).ShouldBe("1,234.50");
    }

    [Fact]
    public void Format_EmptyGroupSeparator_DoesNotGroup()
        => MoneyFormatter.Format(1234567m, Usd with { GroupSeparator = string.Empty }).ShouldBe("$1234567.00");

    [Fact]
    public void Format_UsesWesternDigits_IndependentOfCurrentCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            MoneyFormatter.Format(1234.5m, Usd).ShouldBe("$1,234.50");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Format_NegativeDecimals_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() => MoneyFormatter.Format(1m, Usd, decimals: -1));
}
