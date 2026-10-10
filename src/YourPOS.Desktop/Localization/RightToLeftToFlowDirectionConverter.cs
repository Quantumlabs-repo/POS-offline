using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace YourPOS.Desktop.Localization;

/// <summary>Maps <c>ILocalizationService.IsRightToLeft</c> to a WPF <see cref="FlowDirection"/> (used by <see cref="LocalizationRoot"/>).</summary>
[ValueConversion(typeof(bool), typeof(FlowDirection))]
public sealed class RightToLeftToFlowDirectionConverter : IValueConverter
{
    public static RightToLeftToFlowDirectionConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
