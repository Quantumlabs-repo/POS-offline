namespace YourPOS.Domain.Search;

/// <summary>
/// Digits-only phone normalization for customer phone search (owner ruling D17, DATABASE §3.3 <c>customers.phone_digits</c>).
/// Written to <c>phone_digits</c> whenever a customer's phone is set and applied to every phone search term, so
/// <c>٠٣ ١٢٣ ٤٥٦</c>, <c>03-123456</c> and <c>(03) 123 456</c> all match the prefix <c>03123</c>. The entered phone is kept
/// unchanged for display. Changing this rule requires a reviewed re-normalization of every stored <c>phone_digits</c>.
/// </summary>
public static class PhoneDigitsNormalizer
{
    /// <summary>
    /// Keeps ASCII digits, converts Arabic-Indic (U+0660–U+0669) and Extended Arabic-Indic / Persian (U+06F0–U+06F9) digits to
    /// ASCII, and drops every other character (spaces, dashes, dots, parentheses, <c>+</c>, letters, other scripts' digits).
    /// Returns <see langword="null"/> when the input is null or contains no digit. The result is never longer than the input.
    /// </summary>
    public static string? Normalize(string? phone)
    {
        if (phone is null)
        {
            return null;
        }

        Span<char> buffer = phone.Length <= 256 ? stackalloc char[phone.Length] : new char[phone.Length];
        var length = 0;

        foreach (var c in phone)
        {
            var digit = c switch
            {
                >= '0' and <= '9' => c,
                >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                _ => '\0',
            };

            if (digit != '\0')
            {
                buffer[length++] = digit;
            }
        }

        return length == 0 ? null : new string(buffer[..length]);
    }
}
