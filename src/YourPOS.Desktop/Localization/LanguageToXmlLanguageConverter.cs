using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// Maps <c>ILocalizationService.CurrentLanguage</c> (<c>en</c>, <c>ar</c>, Debug pseudo-locales) to the window root's
/// <c>xml:lang</c> (<see cref="XmlLanguage"/>: WPF font fallback and hyphenation, not number formatting).
/// </summary>
[ValueConversion(typeof(string), typeof(XmlLanguage))]
public sealed class LanguageToXmlLanguageConverter : IValueConverter
{
    public static LanguageToXmlLanguageConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => XmlLanguage.GetLanguage(value is string { Length: > 0 } language ? language : "en");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
