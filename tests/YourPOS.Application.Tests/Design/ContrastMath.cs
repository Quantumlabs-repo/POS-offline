using System.Globalization;

namespace YourPOS.Application.Tests.Design;

/// <summary>WCAG 2.x relative luminance and contrast ratio (DESIGN-SYSTEM §5.2).</summary>
internal static class ContrastMath
{
    public static (byte R, byte G, byte B) ParseHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        var text = hex.TrimStart('#');
        // #AARRGGBB: the alpha channel is irrelevant here (alpha tokens are scrims, never text or text backgrounds).
        if (text.Length == 8)
        {
            text = text[2..];
        }

        text.Length.ShouldBe(6, $"'{hex}' is not #RRGGBB or #AARRGGBB.");
        return (
            byte.Parse(text[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(text[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(text[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    public static double Luminance(string hex)
    {
        var (r, g, b) = ParseHex(hex);
        return (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));
    }

    public static double Ratio(string foreground, string background)
    {
        var a = Luminance(foreground);
        var b = Luminance(background);
        var (light, dark) = a >= b ? (a, b) : (b, a);
        return (light + 0.05) / (dark + 0.05);
    }

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
