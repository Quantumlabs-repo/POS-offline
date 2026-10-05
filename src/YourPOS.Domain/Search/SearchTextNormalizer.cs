using System.Text;

namespace YourPOS.Domain.Search;

/// <summary>
/// Arabic- and case-insensitive search normalization (DATABASE §3.1 "Arabic-aware search", ARCHITECTURE §11.6, U1).
/// Written to <c>search_name</c> whenever a product, customer or supplier name is set, and applied to every search
/// term, so <c>أحمد</c>, <c>احمد</c> and <c>إحمد</c> match each other. Changing this rule requires a reviewed
/// re-normalization of every stored <c>search_name</c>.
/// </summary>
public static class SearchTextNormalizer
{
    private const char Alef = 'ا';
    private const char Heh = 'ه';
    private const char Yeh = 'ي';

    /// <summary>
    /// Applies, in effect: Unicode NFC; invariant lower-case; alef variants (<c>أ إ آ ٱ</c>) → <c>ا</c>; taa marbuta
    /// <c>ة</c> → <c>ه</c>; alef maqsura <c>ى</c> → <c>ي</c>; removal of tatweel (U+0640), Arabic diacritics
    /// (U+064B–U+065F) and superscript alef (U+0670); then trim and collapse whitespace runs to one space.
    /// Whitespace is collapsed last so that removed marks never leave double or edge spaces (the result is idempotent).
    /// </summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var composed = text.Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var builder = new StringBuilder(composed.Length);
        var pendingSpace = false;

        foreach (var c in composed)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (IsRemoved(c))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(Map(c));
        }

        return builder.ToString();
    }

    private static bool IsRemoved(char c) => c is 'ـ' or (>= 'ً' and <= 'ٟ') or 'ٰ';

    private static char Map(char c) => c switch
    {
        'أ' or 'إ' or 'آ' or 'ٱ' => Alef, // أ إ آ ٱ
        'ة' => Heh,                                      // ة
        'ى' => Yeh,                                      // ى
        _ => c,
    };
}
