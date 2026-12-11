using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace YourPOS.Application.Identity.Policies;

/// <summary>
/// The V1 password policy (SECURITY.md §5.3, NIST SP 800-63B adapted to a shop): 8–128 characters (Unicode scalar
/// values after NFC normalization), any characters, no composition rules; rejected when on the embedded
/// common-password blocklist, or when it contains the username, the store name or "yourpos" (case-insensitive).
/// No rotation rules. The same policy applies to the Owner, every user, admin-set temporary passwords and recovery.
/// </summary>
public static class PasswordPolicy
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 128;

    /// <summary>The product name every password must not contain.</summary>
    public const string ProductName = "yourpos";

    /// <summary>Store names shorter than this are not checked (a 1–3 letter name would forbid too many passwords).</summary>
    public const int MinimumCheckedStoreNameLength = 4;

    private const string BlocklistResource = "YourPOS.Application.Identity.Policies.Resources.common-passwords.txt";

    private static readonly Lazy<FrozenSet<string>> Blocklist = new(LoadBlocklist, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The number of blocklisted entries (diagnostics and tests).</summary>
    public static int BlocklistCount => Blocklist.Value.Count;

    /// <summary>NFC normalization applied before checking and before hashing (§5.3).</summary>
    public static string Normalize(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        return password.Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// The policy violations of <paramref name="password"/> as <see cref="IdentityErrorCodes"/> field codes (empty when
    /// acceptable). <paramref name="username"/> and <paramref name="storeName"/> are optional context.
    /// </summary>
    public static IReadOnlyList<string> Check(string password, string? username, string? storeName)
    {
        ArgumentNullException.ThrowIfNull(password);
        var normalized = Normalize(password);
        var violations = new List<string>();

        var length = normalized.EnumerateRunes().Count();
        if (length < MinimumLength)
        {
            violations.Add(IdentityErrorCodes.PasswordTooShort);
        }
        else if (length > MaximumLength)
        {
            violations.Add(IdentityErrorCodes.PasswordTooLong);
        }

        var folded = Fold(normalized);
        if (Blocklist.Value.Contains(folded))
        {
            violations.Add(IdentityErrorCodes.PasswordTooCommon);
        }

        if (Fold(username) is { Length: > 0 } user && folded.Contains(user, StringComparison.Ordinal))
        {
            violations.Add(IdentityErrorCodes.PasswordContainsUsername);
        }

        if (Fold(storeName) is { Length: >= MinimumCheckedStoreNameLength } store && folded.Contains(store, StringComparison.Ordinal))
        {
            violations.Add(IdentityErrorCodes.PasswordContainsStoreName);
        }

        if (folded.Contains(ProductName, StringComparison.Ordinal))
        {
            violations.Add(IdentityErrorCodes.PasswordContainsProductName);
        }

        return violations;
    }

    /// <summary>True when <paramref name="password"/> is on the blocklist (case-insensitive, after NFC).</summary>
    public static bool IsBlocklisted(string password) => Blocklist.Value.Contains(Fold(Normalize(password)));

    private static string Fold(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();

    private static FrozenSet<string> LoadBlocklist()
    {
        using var stream = typeof(PasswordPolicy).Assembly.GetManifestResourceStream(BlocklistResource)
            ?? throw new InvalidOperationException($"The embedded password blocklist '{BlocklistResource}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var entries = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            entries.Add(line.Trim().Normalize(NormalizationForm.FormC).ToLower(CultureInfo.InvariantCulture));
        }

        return entries.ToFrozenSet(StringComparer.Ordinal);
    }
}
