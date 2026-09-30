using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YourPOS.Application.Common;
using YourPOS.Desktop.ErrorHandling;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// Converts <see cref="LocalizedText"/>, <see cref="Error"/> and enum values to display text in the current UI language.
/// As a multi-value converter, the first value is the item and any further values (the current language) only trigger
/// re-evaluation. Plain strings pass through unchanged (already user data, for example a product name).
/// </summary>
public sealed class LocalizedTextConverter : IValueConverter, IMultiValueConverter
{
    public static LocalizedTextConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Render(value);

    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
        => values is { Length: > 0 } ? Render(values[0]) : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static object Render(object? value)
    {
        var source = LocalizationSource.Instance;
        return value switch
        {
            null => string.Empty,
            _ when value == DependencyProperty.UnsetValue => string.Empty,
            string text => text,
            LocalizedText text when source is not null => source.Format(text),
            Error error when source is not null => source.Format(ErrorPresenter.ToText(error)),
            Enum enumValue when source is not null => source[LocalizedText.EnumKey(enumValue)],
            LocalizedText text => "[" + text.Key + "]",
            _ => System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }
}
