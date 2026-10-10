using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Shared <c>bool</c> to <see cref="Visibility"/> converters for templates (no per-dictionary converter resources):
/// <see cref="Collapsed"/> maps true to Visible / false to Collapsed; <see cref="InvertedCollapsed"/> the opposite.
/// Non-bool input maps to the "false" result.
/// </summary>
public sealed class BooleanToVisibilityConverterInstance : IValueConverter
{
    public static readonly BooleanToVisibilityConverterInstance Collapsed = new(invert: false);

    public static readonly BooleanToVisibilityConverterInstance InvertedCollapsed = new(invert: true);

    private readonly bool _invert;

    private BooleanToVisibilityConverterInstance(bool invert) => _invert = invert;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => (value is true) ^ _invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
