using System.Globalization;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// Builds the formatting culture the app uses for quantities, codes, document numbers and dates (ARCHITECTURE §11.6,
/// DESIGN-SYSTEM §13.5). It never comes from the Windows regional settings or the language's default culture:
/// <list type="bullet">
/// <item>Based on the invariant culture, so digits are Western (0–9), the decimal point is "." and no native digits apply.</item>
/// <item><see cref="GregorianCalendar"/> is set explicitly in both languages (no implicit Hijri/Um Al-Qura calendar).</item>
/// <item>Arabic uses the Levantine month names (U1, no month-name setting in V1) and Arabic day names and AM/PM markers.</item>
/// </list>
/// Money is not formatted here: the currency setting (symbol, position, separators, minor units; DATABASE §11) is
/// applied by <c>YourPOS.Presentation.Formatting.MoneyFormatter</c>. Pseudo-locales use the English culture.
/// The store's date pattern (default <c>dd/MM/yyyy</c>) and 12/24 h time setting plug in through <see cref="Create(string, string, bool)"/>.
/// </summary>
public static class FormattingCultureFactory
{
    public const string DefaultShortDatePattern = "dd/MM/yyyy";

    /// <summary>Levantine month names, January to December, plus the 13th empty entry .NET requires.</summary>
    private static readonly string[] _levantineMonths =
    [
        "كانون الثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران",
        "تموز", "آب", "أيلول", "تشرين الأول", "تشرين الثاني", "كانون الأول", string.Empty,
    ];

    /// <summary>Arabic day names, Sunday first (the .NET <see cref="DayOfWeek"/> order).</summary>
    private static readonly string[] _arabicDays =
        ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

    private static readonly string[] _arabicShortestDays = ["ح", "ن", "ث", "ر", "خ", "ج", "س"];

    public static CultureInfo Create(string language) => Create(language, DefaultShortDatePattern, use24HourClock: true);

    public static CultureInfo Create(string language, string shortDatePattern, bool use24HourClock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortDatePattern);
        var pseudo = SupportedLanguages.NormalizePseudoLocale(language);
        var code = SupportedLanguages.Normalize(language)
            ?? (pseudo is null ? null : SupportedLanguages.BaseLanguageOf(pseudo))
            ?? throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported UI language.");

        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();

        var numbers = culture.NumberFormat;
        numbers.DigitSubstitution = DigitShapes.None;
        numbers.NativeDigits = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

        var dates = culture.DateTimeFormat;
        dates.Calendar = new GregorianCalendar(GregorianCalendarTypes.Localized);
        dates.FirstDayOfWeek = DayOfWeek.Monday;
        dates.ShortDatePattern = shortDatePattern;
        dates.LongDatePattern = "d MMMM yyyy";
        dates.ShortTimePattern = use24HourClock ? "HH:mm" : "h:mm tt";
        dates.LongTimePattern = use24HourClock ? "HH:mm:ss" : "h:mm:ss tt";
        dates.FullDateTimePattern = dates.LongDatePattern + " " + dates.LongTimePattern;
        dates.DateSeparator = "/";
        dates.TimeSeparator = ":";

        if (code == SupportedLanguages.Arabic)
        {
            dates.MonthNames = _levantineMonths;
            dates.MonthGenitiveNames = _levantineMonths;
            dates.AbbreviatedMonthNames = _levantineMonths;
            dates.AbbreviatedMonthGenitiveNames = _levantineMonths;
            dates.DayNames = _arabicDays;
            dates.AbbreviatedDayNames = _arabicDays;
            dates.ShortestDayNames = _arabicShortestDays;
            dates.AMDesignator = "ص";
            dates.PMDesignator = "م";
        }
        else
        {
            dates.AMDesignator = "AM";
            dates.PMDesignator = "PM";
        }

        return CultureInfo.ReadOnly(culture);
    }
}
