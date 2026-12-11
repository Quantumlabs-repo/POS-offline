using System.Security.Cryptography;
using System.Text;

namespace YourPOS.Application.Identity.Policies;

/// <summary>
/// The Owner recovery code (SECURITY.md §5.5): 20 characters of Crockford Base32 (100 random bits from
/// <see cref="RandomNumberGenerator"/>), shown grouped as <c>XXXXX-XXXXX-XXXXX-XXXXX</c>. Only its hash (same format as
/// passwords) is stored. Input is normalized before hashing/verifying: case-insensitive, hyphens and whitespace ignored,
/// and the Crockford aliases I/L → 1 and O → 0 accepted.
/// </summary>
public static class OwnerRecoveryCode
{
    public const int Length = 20;
    public const int GroupLength = 5;

    /// <summary>Crockford Base32 alphabet (no I, L, O, U).</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>A new random code in display form (<c>XXXXX-XXXXX-XXXXX-XXXXX</c>).</summary>
    public static string Generate()
    {
        Span<byte> random = stackalloc byte[13]; // 104 bits; the first 100 are used
        RandomNumberGenerator.Fill(random);
        var chars = new char[Length];
        for (var i = 0; i < Length; i++)
        {
            chars[i] = Alphabet[ReadFiveBits(random, i * 5)];
        }

        CryptographicOperations.ZeroMemory(random);
        return Format(new string(chars));
    }

    /// <summary>
    /// The canonical 20-character form of <paramref name="input"/>, or null when it is not a well-formed code
    /// (after removing hyphens/whitespace, upper-casing and mapping I/L → 1, O → 0).
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var builder = new StringBuilder(Length);
        foreach (var raw in input)
        {
            if (raw == '-' || char.IsWhiteSpace(raw))
            {
                continue;
            }

            var c = char.ToUpperInvariant(raw) switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                var other => other,
            };
            if (!Alphabet.Contains(c, StringComparison.Ordinal) || builder.Length == Length)
            {
                return null;
            }

            builder.Append(c);
        }

        return builder.Length == Length ? builder.ToString() : null;
    }

    /// <summary>Groups a canonical 20-character code as <c>XXXXX-XXXXX-XXXXX-XXXXX</c>.</summary>
    public static string Format(string canonical)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        if (canonical.Length != Length)
        {
            throw new ArgumentException("A recovery code has 20 characters.", nameof(canonical));
        }

        return string.Join('-', Enumerable.Range(0, Length / GroupLength).Select(group => canonical.Substring(group * GroupLength, GroupLength)));
    }

    private static int ReadFiveBits(ReadOnlySpan<byte> bytes, int bitOffset)
    {
        var value = 0;
        for (var bit = 0; bit < 5; bit++)
        {
            var position = bitOffset + bit;
            var set = (bytes[position / 8] >> (7 - (position % 8))) & 1;
            value = (value << 1) | set;
        }

        return value;
    }
}
