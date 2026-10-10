using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Visible when the value is a non-empty string or any other non-null object, else Collapsed. Used by the design-system
/// templates for optional parts (icon slots, details, actions) and available to views.
/// </summary>
[ValueConversion(typeof(object), typeof(Visibility))]
public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    public static NotEmptyToVisibilityConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            null => Visibility.Collapsed,
            string text => string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible,
            _ => Visibility.Visible,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
