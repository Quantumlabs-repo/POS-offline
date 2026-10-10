namespace YourPOS.Presentation.Localization;

/// <summary>
/// V1 UI languages (U1). Language codes are stored in <c>users.preferred_language</c> (DATABASE §3.8).
/// <see cref="PseudoLocales"/> are developer-only review languages (DESIGN-SYSTEM §13.12 gate 3): they are never in
/// <see cref="All"/>, never stored, and <see cref="LocalizationService"/> accepts them only when constructed with
/// <c>allowPseudoLocales: true</c> (Debug builds of the Desktop composition root).
/// </summary>
public static class SupportedLanguages
{
    public const string English = "en";
    public const string Arabic = "ar";

    /// <summary>Pseudo-localized English: accented, about 40 % longer, bracketed (truncation and hard-coded text).</summary>
    public const string PseudoLocale = "qps-ploc";

    /// <summary>The same pseudo strings laid out right-to-left (mirroring review without reading Arabic).</summary>
    public const string PseudoLocaleMirrored = "qps-plocm";

    /// <summary>The product languages (what users can choose and what is stored).</summary>
    public static IReadOnlyList<string> All { get; } = [English, Arabic];

    /// <summary>Debug-only review languages; see the type remarks.</summary>
    public static IReadOnlyList<string> PseudoLocales { get; } = [PseudoLocale, PseudoLocaleMirrored];

    /// <summary>Normalizes a product language code (<c>"AR"</c> → <c>"ar"</c>); returns <see langword="null"/> when unsupported.</summary>
    public static string? Normalize(string? language)
    {
        var code = Clean(language);
        return code is English or Arabic ? code : null;
    }

    /// <summary>Normalizes a pseudo-locale code; returns <see langword="null"/> when it is not one.</summary>
    public static string? NormalizePseudoLocale(string? language)
    {
        var code = Clean(language);
        return code is PseudoLocale or PseudoLocaleMirrored ? code : null;
    }

    public static bool IsPseudoLocale(string language) => language is PseudoLocale or PseudoLocaleMirrored;

    public static bool IsRightToLeft(string language) => language is Arabic or PseudoLocaleMirrored;

    /// <summary>The product language whose resources, plural rules and formatting a language uses (pseudo → English).</summary>
    public static string BaseLanguageOf(string language) => IsPseudoLocale(language) ? English : language;

    private static string? Clean(string? language)
        => string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant();
}
