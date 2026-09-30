using System.Text.RegularExpressions;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Formats and parses option validation failures as <c>[Section:Key] reason</c>. The key lets the configuration error
/// screen name the bad setting (ARCHITECTURE §12) without echoing the configured value.
/// </summary>
public static partial class OptionsFailure
{
    public static string For(string key, string reason) => $"[{key}] {reason}";

    /// <summary>Extracts the configuration key from a failure message, or null when it has no key prefix.</summary>
    public static string? KeyOf(string failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var match = KeyPattern().Match(failure);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"^\[([^\]]+)\]")]
    private static partial Regex KeyPattern();
}
