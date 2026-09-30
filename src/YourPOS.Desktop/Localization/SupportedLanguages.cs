namespace YourPOS.Desktop.Localization;

/// <summary>V1 UI languages (U1). Language codes are stored in <c>users.preferred_language</c> (DATABASE §3.8).</summary>
public static class SupportedLanguages
{
    public const string English = "en";
    public const string Arabic = "ar";

    public static IReadOnlyList<string> All { get; } = [English, Arabic];

    /// <summary>Normalizes a language code (<c>"AR"</c> → <c>"ar"</c>); returns <see langword="null"/> when unsupported.</summary>
    public static string? Normalize(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var code = language.Trim().ToLowerInvariant();
        return code is English or Arabic ? code : null;
    }

    public static bool IsRightToLeft(string language) => language == Arabic;
}
