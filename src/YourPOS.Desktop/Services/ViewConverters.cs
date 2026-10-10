using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YourPOS.Desktop.Controls;
using YourPOS.Desktop.Localization;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Shell;

namespace YourPOS.Desktop.Services;

/// <summary>
/// Small one-way converters the shell views need to map Presentation enums to design-system values (no logic of their
/// own). Exposed as <c>{x:Static svc:ViewConverters.Name}</c>.
/// </summary>
public static class ViewConverters
{
    /// <summary>Visible when the bound enum's name is one of the <c>|</c>-separated names in the converter parameter.</summary>
    public static IValueConverter EnumIn { get; } = new EnumInConverter();

    /// <summary><see cref="BadgeTone"/> to <see cref="BadgeVariant"/> (same member names).</summary>
    public static IValueConverter ToneToVariant { get; } = new ToneToVariantConverter();

    /// <summary><see cref="LicenseBannerSeverity"/> to <see cref="BannerSeverity"/> (same member names).</summary>
    public static IValueConverter LicenseToBanner { get; } = new LicenseToBannerConverter();

    /// <summary>Visible when the bound object is not null.</summary>
    public static IValueConverter NotNull { get; } = new NullVisibilityConverter(invert: false);

    /// <summary>Visible when the bound object is null.</summary>
    public static IValueConverter IsNull { get; } = new NullVisibilityConverter(invert: true);

    /// <summary>Visible when a collection has items.</summary>
    public static IValueConverter AnyItems { get; } = new AnyItemsConverter();

    /// <summary>A decimal as money in the store currency (<c>DisplayFormatSource.Currency</c>); parameter <c>nosymbol</c> omits the symbol. Never CurrentCulture.</summary>
    public static IValueConverter Money { get; } = new MoneyConverter();

    /// <summary>A decimal as a quantity with the number of decimals given by the parameter (default 0), in the UI formatting culture.</summary>
    public static IValueConverter Quantity { get; } = new QuantityConverter();

    private sealed class MoneyConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is decimal amount
                ? MoneyFormatter.Format(amount, DisplayFormatSource.Currency, includeSymbol: !string.Equals(parameter as string, "nosymbol", StringComparison.Ordinal))
                : string.Empty;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class QuantityConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not decimal quantity)
            {
                return string.Empty;
            }

            var decimals = parameter is string text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            return QuantityFormatter.Format(quantity, decimals, LocalizationSource.Instance?.FormattingCulture ?? CultureInfo.InvariantCulture);
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class EnumInConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is not null && parameter is string names && names.Split('|').Contains(value.ToString(), StringComparer.Ordinal)
                ? Visibility.Visible
                : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class ToneToVariantConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is BadgeTone tone ? Enum.Parse<BadgeVariant>(tone.ToString()) : BadgeVariant.Neutral;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class LicenseToBannerConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is LicenseBannerSeverity severity ? Enum.Parse<BannerSeverity>(severity.ToString()) : BannerSeverity.Warning;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class NullVisibilityConverter(bool invert) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => (value is not null) ^ invert ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class AnyItemsConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is System.Collections.IEnumerable items && items.GetEnumerator().MoveNext() ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
