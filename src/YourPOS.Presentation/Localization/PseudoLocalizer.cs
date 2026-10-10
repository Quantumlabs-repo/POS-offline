using System.Text;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// Builds the Debug-only pseudo-locale strings (DESIGN-SYSTEM §13.12 gate 3) from the English resources:
/// ASCII letters are replaced by accented look-alikes, the text is padded to about 140 % of its length and bracketed
/// (<c>"Save"</c> → <c>"[Šåṽé ·]"</c>), so untranslated literals, truncation and clipped brackets are visible.
/// Placeholders (<c>{name}</c>, <c>{0:N2}</c>) and escaped braces (<c>{{</c>, <c>}}</c>) are copied untouched, so
/// formatting still works. <c>qps-plocm</c> uses the same text; its right-to-left layout comes from
/// <see cref="ILocalizationService.IsRightToLeft"/>.
/// </summary>
public static class PseudoLocalizer
{
    /// <summary>Target length growth (DESIGN-SYSTEM §13.12: "+40% longer").</summary>
    public const double ExpansionFactor = 0.4;

    private const char Padding = '·';

    private const string Plain = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private const string Accented = "ÅƁÇĐÉƑĜĤÎĴĶĻṀÑÖÞǪŔŠŢÛṼŴẊÝŽåƀçðéƒĝĥîĵķļɱñöþǫŕšţûṽŵẋýž";

    public static string Transform(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return text;
        }

        var builder = new StringBuilder((int)(text.Length * 1.5) + 4);
        builder.Append('[');
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                builder.Append(c).Append(c);
                i += 2;
                continue;
            }

            if (c == '{')
            {
                var close = text.IndexOf('}', i + 1);
                if (close > i)
                {
                    builder.Append(text, i, close - i + 1);
                    i = close + 1;
                    continue;
                }
            }

            var index = Plain.IndexOf(c, StringComparison.Ordinal);
            builder.Append(index < 0 ? c : Accented[index]);
            i++;
        }

        var padding = Math.Max(1, (int)Math.Ceiling(text.Length * ExpansionFactor) - 2);
        builder.Append(' ').Append(Padding, padding).Append(']');
        return builder.ToString();
    }
}
