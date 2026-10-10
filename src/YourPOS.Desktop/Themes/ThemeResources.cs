using System.Windows;

namespace YourPOS.Desktop.Themes;

/// <summary>
/// Runtime swaps of the design-system overlays (DESIGN-SYSTEM §12.1 item 10, §13.3, §14.2). Both overlays are merged
/// LAST into the application resources, so their keys win over Themes/Theme.xaml, and they are removed again to
/// restore the defaults; everything that must follow them references the keys with DynamicResource (LineHeight.* in
/// the Type.* styles, Brush.* inside control templates). Call on the UI thread.
/// <list type="bullet">
/// <item><see cref="ApplyLanguage"/>: Arabic line heights (Typography.Arabic.xaml) while the UI is right-to-left.
/// Wire to <c>ILocalizationService.LanguageChanged</c> (and once at startup).</item>
/// <item><see cref="ApplyHighContrast"/>: Brush.* mapped to SystemColors (Brushes.HighContrast.xaml). Wire to
/// <c>SystemParameters.HighContrast</c> at startup and on <c>SystemParameters.StaticPropertyChanged</c>
/// ("HighContrast").</item>
/// </list>
/// </summary>
public static class ThemeResources
{
    private const string AssemblyPrefix = "/YourPOS;component/Themes/Tokens/";

    private static readonly Uri ArabicTypography = new(AssemblyPrefix + "Typography.Arabic.xaml", UriKind.Relative);
    private static readonly Uri HighContrastBrushes = new(AssemblyPrefix + "Brushes.HighContrast.xaml", UriKind.Relative);

    public static void ApplyLanguage(ResourceDictionary appResources, bool rightToLeft)
        => SetOverlay(appResources, ArabicTypography, rightToLeft);

    public static void ApplyHighContrast(ResourceDictionary appResources, bool on)
        => SetOverlay(appResources, HighContrastBrushes, on);

    /// <summary>True when the overlay with this source is currently merged (for tests and diagnostics).</summary>
    public static bool IsArabicTypographyApplied(ResourceDictionary appResources) => Find(appResources, ArabicTypography) is not null;

    public static bool IsHighContrastApplied(ResourceDictionary appResources) => Find(appResources, HighContrastBrushes) is not null;

    private static void SetOverlay(ResourceDictionary appResources, Uri source, bool on)
    {
        ArgumentNullException.ThrowIfNull(appResources);
        var existing = Find(appResources, source);
        if (on && existing is null)
        {
            appResources.MergedDictionaries.Add(new ResourceDictionary { Source = source });
        }
        else if (!on && existing is not null)
        {
            appResources.MergedDictionaries.Remove(existing);
        }
    }

    private static ResourceDictionary? Find(ResourceDictionary appResources, Uri source)
    {
        var fileName = source.OriginalString[(source.OriginalString.LastIndexOf('/') + 1)..];
        return appResources.MergedDictionaries.FirstOrDefault(dictionary =>
            dictionary.Source is { } current
            && current.OriginalString.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
    }
}
