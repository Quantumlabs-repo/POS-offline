using System.Globalization;
using System.Text;

namespace YourPOS.Presentation.Formatting;

/// <summary>Why <see cref="NumericInputParser.TryParse(string, int, CurrencyFormat, out decimal, out NumericInputError)"/> rejected the text.</summary>
public enum NumericInputError
{
    None,

    /// <summary>Nothing but whitespace was entered.</summary>
    Empty,

    /// <summary>A character that is not a digit, separator or (allowed) minus sign, or a malformed number.</summary>
    InvalidCharacters,

    /// <summary>More significant decimals than the field allows. The value is rejected, never rounded.</summary>
    TooManyDecimals,

    /// <summary>The number is too large for a <see cref="decimal"/>.</summary>
    OutOfRange,
}

/// <summary>
/// Parses money and quantity input (DESIGN-SYSTEM §13.5) without <c>CurrentCulture</c>. Rules, in order:
/// <list type="number">
/// <item>Arabic-Indic (U+0660–0669) and Extended Arabic-Indic (U+06F0–06F9) digits become Western digits; the Arabic
/// decimal separator U+066B is a decimal separator and the Arabic thousands separator U+066C is a group separator.</item>
/// <item>Whitespace (including no-break spaces) and the format's group separator are removed wherever they occur
/// (grouping positions are not validated: "1,2,3" is 123).</item>
/// <item>Exactly zero or one decimal separator: the format's <see cref="CurrencyFormat.DecimalSeparator"/> or ".",
/// except that "." is a group separator when the format groups with ".".</item>
/// <item>An optional leading '-' or U+2212 only when negatives are allowed; otherwise it is an invalid character.</item>
/// <item>Trailing fractional zeros are not significant ("1.500" is 1.5); more significant decimals than
/// <c>maxDecimals</c> fail with <see cref="NumericInputError.TooManyDecimals"/> — no silent rounding.</item>
/// </list>
/// </summary>
public static class NumericInputParser
{
    private const char ArabicDecimalSeparator = '٫';
    private const char ArabicThousandsSeparator = '٬';
    private const char MinusSign = '−';

    public static bool TryParse(string text, int maxDecimals, CurrencyFormat format, out decimal value, out NumericInputError error)
        => TryParse(text, maxDecimals, format, allowNegative: false, out value, out error);

    public static bool TryParse(
        string text, int maxDecimals, CurrencyFormat format, bool allowNegative, out decimal value, out NumericInputError error)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDecimals);
        value = 0m;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = NumericInputError.Empty;
            return false;
        }

        var group = format.GroupSeparator ?? string.Empty;
        var dotIsGroup = group == ".";
        var canonical = new StringBuilder(text.Length);
        var negative = false;
        var sawDecimal = false;
        var normalized = NormalizeDigits(text.Trim());

        for (var i = 0; i < normalized.Length;)
        {
            var c = normalized[i];
            if (c is >= '0' and <= '9')
            {
                canonical.Append(c);
                i++;
            }
            else if ((c == '-' || c == MinusSign) && allowNegative && i == 0)
            {
                negative = true;
                i++;
            }
            else if (char.IsWhiteSpace(c) || c == ArabicThousandsSeparator)
            {
                i++;
            }
            else if (group.Length > 0 && string.CompareOrdinal(normalized, i, group, 0, group.Length) == 0)
            {
                i += group.Length;
            }
            else if (IsDecimalSeparatorAt(normalized, i, format.DecimalSeparator, dotIsGroup, out var length))
            {
                if (sawDecimal)
                {
                    error = NumericInputError.InvalidCharacters;
                    return false;
                }

                sawDecimal = true;
                canonical.Append('.');
                i += length;
            }
            else
            {
                error = NumericInputError.InvalidCharacters;
                return false;
            }
        }

        var number = canonical.ToString();
        if (number.Length == 0 || number == ".")
        {
            error = NumericInputError.InvalidCharacters;
            return false;
        }

        var dot = number.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0 && number[(dot + 1)..].TrimEnd('0').Length > maxDecimals)
        {
            error = NumericInputError.TooManyDecimals;
            return false;
        }

        if (!decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            error = NumericInputError.OutOfRange;
            return false;
        }

        value = negative && parsed != 0m ? -parsed : parsed;
        error = NumericInputError.None;
        return true;
    }

    /// <summary>
    /// Whether a typed character can be part of a number in this format (for input filtering): Western and Arabic-Indic
    /// digits, the decimal separators ('.', the format's, U+066B), group separators (the format's, U+066C), spaces, and
    /// '-' / U+2212 when <paramref name="allowNegative"/>.
    /// </summary>
    public static bool IsAllowedCharacter(char c, CurrencyFormat format, bool allowNegative)
    {
        ArgumentNullException.ThrowIfNull(format);
        return c is >= '0' and <= '9' or >= '٠' and <= '٩' or >= '۰' and <= '۹'
            || c is '.' or ArabicDecimalSeparator or ArabicThousandsSeparator or ' ' or ' ' or ' '
            || (format.DecimalSeparator ?? string.Empty).Contains(c, StringComparison.Ordinal)
            || (format.GroupSeparator ?? string.Empty).Contains(c, StringComparison.Ordinal)
            || (allowNegative && c is '-' or MinusSign);
    }

    /// <summary>Replaces Arabic-Indic (U+0660–0669) and Extended Arabic-Indic (U+06F0–06F9) digits with 0–9.</summary>
    public static string NormalizeDigits(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var chars = text.ToCharArray();
        var changed = false;
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c is >= '٠' and <= '٩')
            {
                chars[i] = (char)('0' + (c - '٠'));
                changed = true;
            }
            else if (c is >= '۰' and <= '۹')
            {
                chars[i] = (char)('0' + (c - '۰'));
                changed = true;
            }
        }

        return changed ? new string(chars) : text;
    }

    private static bool IsDecimalSeparatorAt(string text, int index, string? decimalSeparator, bool dotIsGroup, out int length)
    {
        if (!string.IsNullOrEmpty(decimalSeparator)
            && string.CompareOrdinal(text, index, decimalSeparator, 0, decimalSeparator.Length) == 0)
        {
            length = decimalSeparator.Length;
            return true;
        }

        var c = text[index];
        length = 1;
        return c == ArabicDecimalSeparator || (c == '.' && !dotIsGroup);
    }
}
