namespace YourPOS.Domain.Identity;

/// <summary>Supported UI languages (U1): the values of <c>users.preferred_language</c> (<c>CHECK IN ('en','ar')</c>).</summary>
public static class UiLanguages
{
    public const string English = "en";
    public const string Arabic = "ar";

    public static IReadOnlyList<string> All { get; } = [English, Arabic];

    public static bool IsSupported(string? language) => language is English or Arabic;
}
