using System.Text.RegularExpressions;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// The redaction vocabulary of ARCHITECTURE §14 / SECURITY.md §12: any property whose name contains one of these
/// fragments (case-insensitive) is masked. Over-masking (for example a drawer <c>Pin</c> number) is accepted.
/// </summary>
public static partial class SensitivePropertyNames
{
    public const string Mask = "***";

    private static readonly string[] Fragments =
        ["Password", "Pin", "Secret", "Token", "PrivateKey", "Credential", "ConnectionString"];

    public static bool IsSensitive(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var fragment in Fragments)
        {
            if (name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Defence in depth for free text: masks <c>Password=…</c> / <c>Pwd=…</c> segments of anything that looks like a
    /// connection string. Returns the input unchanged when nothing matched.
    /// </summary>
    public static string MaskInlineSecrets(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Contains('=', StringComparison.Ordinal) ? InlineSecret().Replace(text, "$1=" + Mask) : text;
    }

    [GeneratedRegex("""(?i)\b(password|pwd)\s*=\s*("[^"]*"|'[^']*'|[^;]*)""")]
    private static partial Regex InlineSecret();
}
