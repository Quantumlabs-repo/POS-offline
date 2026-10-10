namespace YourPOS.Presentation.Localization;

/// <summary>CLDR plural categories; the resource key suffix is the lower-case name (<c>Checkout.ItemCount.few</c>).</summary>
public enum PluralCategory
{
    Zero,
    One,
    Two,
    Few,
    Many,
    Other,
}

/// <summary>
/// CLDR cardinal plural rules for the V1 languages (DESIGN-SYSTEM §13.10), integer counts only:
/// <list type="bullet">
/// <item><b>en</b> (and the pseudo-locales): 1 → one; everything else → other.</item>
/// <item><b>ar</b>: 0 → zero; 1 → one; 2 → two; n mod 100 in 3–10 → few; n mod 100 in 11–99 → many; else other
/// (100, 101, 102 … → other).</item>
/// </list>
/// A count with a fractional part (a weight such as 1.5 kg) always selects <see cref="PluralCategory.Other"/>; a
/// negative count uses its absolute value.
/// </summary>
public static class PluralRules
{
    public static PluralCategory Select(string language, decimal count)
    {
        ArgumentNullException.ThrowIfNull(language);
        var n = Math.Abs(count);
        if (n != decimal.Truncate(n))
        {
            return PluralCategory.Other;
        }

        return SupportedLanguages.BaseLanguageOf(language) == SupportedLanguages.Arabic ? Arabic(n) : English(n);
    }

    /// <summary>The resource-key suffix of a category: <c>zero</c>, <c>one</c>, <c>two</c>, <c>few</c>, <c>many</c>, <c>other</c>.</summary>
    public static string KeySuffix(PluralCategory category) => category switch
    {
        PluralCategory.Zero => "zero",
        PluralCategory.One => "one",
        PluralCategory.Two => "two",
        PluralCategory.Few => "few",
        PluralCategory.Many => "many",
        PluralCategory.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown plural category."),
    };

    /// <summary>The categories a language's plural families must define (parity rule, DESIGN-SYSTEM §13.10).</summary>
    public static IReadOnlyList<PluralCategory> CategoriesOf(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        return SupportedLanguages.BaseLanguageOf(language) == SupportedLanguages.Arabic
            ? [PluralCategory.Zero, PluralCategory.One, PluralCategory.Two, PluralCategory.Few, PluralCategory.Many, PluralCategory.Other]
            : [PluralCategory.One, PluralCategory.Other];
    }

    private static PluralCategory English(decimal n) => n == 1 ? PluralCategory.One : PluralCategory.Other;

    private static PluralCategory Arabic(decimal n)
    {
        if (n == 0)
        {
            return PluralCategory.Zero;
        }

        if (n == 1)
        {
            return PluralCategory.One;
        }

        if (n == 2)
        {
            return PluralCategory.Two;
        }

        var mod100 = n % 100;
        return mod100 switch
        {
            >= 3 and <= 10 => PluralCategory.Few,
            >= 11 and <= 99 => PluralCategory.Many,
            _ => PluralCategory.Other,
        };
    }
}
