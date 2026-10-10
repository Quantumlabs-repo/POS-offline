using System.Globalization;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Localization;

public sealed class FormattingCultureFactoryTests
{
    private static readonly DateTime Afternoon = new(2026, 9, 30, 15, 7, 0, DateTimeKind.Unspecified);

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Create_UsesGregorianCalendarAndWesternDigits(string language)
    {
        var culture = FormattingCultureFactory.Create(language);

        culture.Calendar.ShouldBeOfType<GregorianCalendar>();
        culture.DateTimeFormat.Calendar.ShouldBeOfType<GregorianCalendar>();
        culture.NumberFormat.NativeDigits.ShouldBe(["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"]);
        culture.NumberFormat.DigitSubstitution.ShouldBe(DigitShapes.None);
        1234.5m.ToString("N2", culture).ShouldBe("1,234.50");
        Afternoon.ToString("d", culture).ShouldBe("30/09/2026");
        culture.IsReadOnly.ShouldBeTrue();
    }

    [Fact]
    public void Create_Arabic_UsesLevantineMonthNames()
    {
        var names = FormattingCultureFactory.Create("ar").DateTimeFormat.MonthNames;

        names[0].ShouldBe("كانون الثاني");
        names[1].ShouldBe("شباط");
        names[8].ShouldBe("أيلول");
        names[11].ShouldBe("كانون الأول");
        Afternoon.ToString("D", FormattingCultureFactory.Create("ar")).ShouldBe("30 أيلول 2026");
    }

    [Fact]
    public void Create_English_UsesEnglishMonthNames()
        => Afternoon.ToString("D", FormattingCultureFactory.Create("en")).ShouldBe("30 September 2026");

    [Fact]
    public void Create_24Hour_IsDefault() => Afternoon.ToString("t", FormattingCultureFactory.Create("ar")).ShouldBe("15:07");

    [Theory]
    [InlineData("en", "3:07 PM")]
    [InlineData("ar", "3:07 م")]
    public void Create_12Hour_UsesLanguageMarkers(string language, string expected)
        => Afternoon.ToString("t", FormattingCultureFactory.Create(language, "dd/MM/yyyy", use24HourClock: false)).ShouldBe(expected);

    [Fact]
    public void Create_CustomShortDatePattern_IsApplied()
        => Afternoon.ToString("d", FormattingCultureFactory.Create("en", "yyyy-MM-dd", use24HourClock: true)).ShouldBe("2026-09-30");

    [Fact]
    public void Create_PseudoLocale_UsesEnglishCulture()
        => Afternoon.ToString("D", FormattingCultureFactory.Create(SupportedLanguages.PseudoLocaleMirrored)).ShouldBe("30 September 2026");

    [Fact]
    public void Create_UnsupportedLanguage_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() => FormattingCultureFactory.Create("fr"));
}
