namespace YourPOS.Desktop.Behaviors;

/// <summary>
/// Pure "first strong character" detection (a simplified Unicode bidi paragraph-level rule P2): WPF-free so it can be
/// unit-tested and later moved to Presentation. Digits (including Arabic-Indic), punctuation, symbols, spaces and
/// combining marks are not strong. LRM/RLM count as strong.
/// </summary>
public static class BidiDetection
{
    private const char LeftToRightMark = '\u200E';
    private const char RightToLeftMark = '\u200F';

    public static TextReadingDirection FirstStrongDirection(string? text) => Detect(text).Direction;

    public static (TextReadingDirection Direction, TextScript Script) Detect(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (TextReadingDirection.Neutral, TextScript.None);
        }

        foreach (var c in text)
        {
            var script = Classify(c);
            switch (script)
            {
                case TextScript.None:
                    continue;
                case TextScript.Arabic:
                case TextScript.Hebrew:
                    return (TextReadingDirection.RightToLeft, script);
                default:
                    return (TextReadingDirection.LeftToRight, script);
            }
        }

        return (TextReadingDirection.Neutral, TextScript.None);
    }

    /// <summary>The strong script of one UTF-16 unit, or <see cref="TextScript.None"/> when it is not strong.</summary>
    public static TextScript Classify(char c)
    {
        if (c == LeftToRightMark)
        {
            return TextScript.OtherLeftToRight;
        }

        if (c == RightToLeftMark)
        {
            return TextScript.Arabic;
        }

        if (c is >= '\u0590' and <= '\u05FF' or >= '\uFB1D' and <= '\uFB4F')
        {
            return IsHebrewStrong(c) ? TextScript.Hebrew : TextScript.None;
        }

        if (c is >= '\u0600' and <= '\u08FF' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF')
        {
            return IsArabicStrong(c) ? TextScript.Arabic : TextScript.None;
        }

        if (!char.IsLetter(c))
        {
            return TextScript.None;
        }

        return c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00C0' and <= '\u024F' or >= '\u1E00' and <= '\u1EFF'
            ? TextScript.Latin
            : TextScript.OtherLeftToRight;
    }

    private static bool IsHebrewStrong(char c)
        // Points/cantillation marks (U+0591-05C7) are non-spacing; letters and punctuation-like letters are strong R.
        => c is >= '\u05D0' and <= '\u05F4' or >= '\uFB1D' and <= '\uFB4F' && c != '\uFB1E';

    private static bool IsArabicStrong(char c)
    {
        // Weak/neutral members of the Arabic blocks: Arabic-Indic and Extended digits (AN/EN), the decimal and
        // thousands separators, the Arabic comma (CS), combining marks (NSM) and the BOM/ZWNBSP.
        if (c is >= '\u0660' and <= '\u0669' or >= '\u06F0' and <= '\u06F9' or '\u066B' or '\u066C' or '\u060C'
            or >= '\u0600' and <= '\u0605' or '\uFEFF')
        {
            return false;
        }

        if (c is >= '\u0610' and <= '\u061A' or >= '\u064B' and <= '\u065F' or '\u0670' or >= '\u06D6' and <= '\u06DC'
            or >= '\u06DF' and <= '\u06E4' or '\u06E7' or '\u06E8' or >= '\u06EA' and <= '\u06ED' or >= '\u08D3' and <= '\u08FF')
        {
            return false;
        }

        return true;
    }
}
