using System.Globalization;
using System.Text;

namespace YourPOS.Presentation.Formatting;

/// <summary>
/// Formats money for display with the store's <see cref="CurrencyFormat"/> (DESIGN-SYSTEM §13.5, §13.14; P3-D7).
/// The output is one token that the view renders as an isolated left-to-right run, identical in both UI languages.
/// <list type="bullet">
/// <item><b>Digits</b> are always Western (0–9); never <c>CurrentCulture</c>.</item>
/// <item><b>Decimals:</b> <see cref="CurrencyFormat.MinorUnits"/> unless <c>decimals</c> is given. Rounding to fewer
/// decimals than the value has uses <see cref="MidpointRounding.AwayFromZero"/>; this is display only and is never used
/// for stored or calculated values (those use the Domain rounding policy).</item>
/// <item><b>Grouping:</b> <see cref="CurrencyFormat.GroupSeparator"/> every three integer digits; empty = no grouping.</item>
/// <item><b>Negative</b> values start with U+2212 MINUS SIGN, physically left of everything else, including a prefix
/// symbol: <c>"−$1.50"</c>, <c>"−1.50 ل.ل."</c>. A value that rounds to zero is shown without a sign.</item>
/// <item><b>Symbol spacing:</b> a prefix symbol that is a single non-letter character (<c>$</c>, <c>€</c>, <c>£</c>)
/// attaches directly (<c>"$1.50"</c>); any other prefix symbol (<c>LBP</c>, <c>US$</c>) and every suffix symbol is
/// separated by U+00A0 NO-BREAK SPACE (<c>"150,000 ل.ل."</c>), so the token never wraps. An empty symbol, or
/// <c>includeSymbol: false</c>, prints the number only.</item>
/// </list>
/// </summary>
public static class MoneyFormatter
{
    public const char MinusSign = '−';

    public const char NoBreakSpace = ' ';

    /// <summary>The largest number of decimals a <see cref="decimal"/> can carry.</summary>
    private const int MaxDecimals = 28;

    public static string Format(decimal amount, CurrencyFormat format, bool includeSymbol = true, int? decimals = null)
    {
        ArgumentNullException.ThrowIfNull(format);
        var places = decimals ?? format.MinorUnits;
        ArgumentOutOfRangeException.ThrowIfNegative(places, nameof(decimals));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(places, MaxDecimals, nameof(decimals));
        if (string.IsNullOrEmpty(format.DecimalSeparator) && places > 0)
        {
            throw new ArgumentException("The currency format has no decimal separator.", nameof(format));
        }

        var rounded = Math.Round(amount, places, MidpointRounding.AwayFromZero);
        var negative = rounded < 0;
        var number = FormatNumber(Math.Abs(rounded), places, format.DecimalSeparator, format.GroupSeparator ?? string.Empty);

        var symbol = includeSymbol ? format.Symbol ?? string.Empty : string.Empty;
        var result = new StringBuilder(number.Length + symbol.Length + 2);
        if (negative)
        {
            result.Append(MinusSign);
        }

        if (symbol.Length > 0 && format.SymbolPosition == CurrencySymbolPosition.Prefix)
        {
            result.Append(symbol);
            if (!AttachesDirectly(symbol))
            {
                result.Append(NoBreakSpace);
            }
        }

        result.Append(number);

        if (symbol.Length > 0 && format.SymbolPosition == CurrencySymbolPosition.Suffix)
        {
            result.Append(NoBreakSpace).Append(symbol);
        }

        return result.ToString();
    }

    /// <summary>Formats a non-negative value with exactly <paramref name="places"/> decimals and the given separators.</summary>
    internal static string FormatNumber(decimal value, int places, string decimalSeparator, string groupSeparator)
    {
        var invariant = value.ToString("F" + places.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var dot = invariant.IndexOf('.', StringComparison.Ordinal);
        var integerDigits = dot < 0 ? invariant : invariant[..dot];
        var fraction = dot < 0 ? string.Empty : invariant[(dot + 1)..];

        var builder = new StringBuilder(invariant.Length + (integerDigits.Length / 3 * Math.Max(groupSeparator.Length, 1)) + 1);
        for (var i = 0; i < integerDigits.Length; i++)
        {
            if (i > 0 && groupSeparator.Length > 0 && (integerDigits.Length - i) % 3 == 0)
            {
                builder.Append(groupSeparator);
            }

            builder.Append(integerDigits[i]);
        }

        if (places > 0)
        {
            builder.Append(decimalSeparator).Append(fraction);
        }

        return builder.ToString();
    }

    private static bool AttachesDirectly(string symbol) => symbol.Length == 1 && !char.IsLetter(symbol[0]);
}
