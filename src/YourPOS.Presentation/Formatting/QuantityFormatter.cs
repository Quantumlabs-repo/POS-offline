using System.Globalization;

namespace YourPOS.Presentation.Formatting;

/// <summary>
/// Formats quantities (counts and weights) for display (DESIGN-SYSTEM §13.5): exactly <c>decimals</c> places
/// (0 for counted items, 3 for weights: <c>"1.250"</c>), rounded <see cref="MidpointRounding.AwayFromZero"/> for
/// display only, grouped and separated per the <c>culture</c> argument (pass
/// <c>ILocalizationService.FormattingCulture</c>: Western digits, "." decimal, "," grouping), and a negative value
/// (stock corrections) starts with U+2212. Units ("kg"/"كغ") are words of the UI language and are not added here.
/// </summary>
public static class QuantityFormatter
{
    public static string Format(decimal quantity, int decimals, IFormatProvider culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(decimals, 28);

        var numbers = NumberFormatInfo.GetInstance(culture);
        var rounded = Math.Round(quantity, decimals, MidpointRounding.AwayFromZero);
        var text = MoneyFormatter.FormatNumber(Math.Abs(rounded), decimals, numbers.NumberDecimalSeparator, numbers.NumberGroupSeparator);
        return rounded < 0 ? MoneyFormatter.MinusSign + text : text;
    }
}
