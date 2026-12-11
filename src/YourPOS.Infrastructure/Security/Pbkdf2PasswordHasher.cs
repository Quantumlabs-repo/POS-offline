using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using YourPOS.Application.Abstractions.Identity;

namespace YourPOS.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 password and recovery-code hasher (SECURITY.md §5.1–§5.2): 600,000 iterations, 16-byte salt from
/// <see cref="RandomNumberGenerator"/>, 32-byte output, NFC-normalized UTF-8 input, constant-time comparison, encoded as
/// <c>$pbkdf2-sha256$v=1$i=&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c> (standard Base64 without padding).
/// Stored data is parsed strictly and never throws: anything that is not a well-formed hash of a known scheme/version
/// is <see cref="PasswordVerificationResult.UnsupportedFormat"/> (fail closed). The CPU work runs on the thread pool.
/// Stateless and thread-safe (registered as a singleton).
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    /// <summary>The current iteration target (SECURITY.md §5.1). Lowering it requires Project Lead approval.</summary>
    public const int DefaultIterations = 600_000;

    public const string Scheme = "pbkdf2-sha256";
    public const int FormatVersion = 1;
    public const int SaltSize = 16;
    public const int HashSize = 32;

    /// <summary>Iteration counts outside 1..MaximumIterations are treated as corrupt data, not as work to perform.</summary>
    internal const int MaximumIterations = 10_000_000;

    // Lengths a stored hash may have and still be accepted (and then rehashed to the current 16/32). Anything outside
    // is corrupt: it is never verified, so a tampered row cannot make the hasher do unbounded or degenerate work.
    private const int MinimumStoredSaltSize = 8;
    private const int MaximumStoredSaltSize = 64;
    private const int MinimumStoredHashSize = 16;
    private const int MaximumStoredHashSize = 64;

    private const string Prefix = "$" + Scheme + "$v=1$i=";

    /// <summary>
    /// A fixed hash of a random, discarded secret at <see cref="DefaultIterations"/>: the target of dummy verifications
    /// for unknown usernames (SECURITY.md §5.4). It can never match a real input in practice.
    /// </summary>
    internal const string PrecomputedDummyHash =
        "$pbkdf2-sha256$v=1$i=600000$71sJbGZgE5XojjT5PPnNhg$vhsSuXRxgatIZk3Pffn2I/Y469GTiNWsMnC4we+F+hU";

    private readonly int _iterations;
    private readonly Lazy<string> _dummyHash;

    /// <summary>Production hasher with the current parameters (600,000 iterations).</summary>
    public Pbkdf2PasswordHasher()
        : this(DefaultIterations)
    {
    }

    /// <summary>Test seam: a hasher with a different iteration target (fast tests, rehash scenarios).</summary>
    internal Pbkdf2PasswordHasher(int iterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaximumIterations);
        _iterations = iterations;
        _dummyHash = iterations == DefaultIterations
            ? new Lazy<string>(PrecomputedDummyHash)
            : new Lazy<string>(() => Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(24))), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The iteration count new hashes are produced with.</summary>
    internal int Iterations => _iterations;

    public Task<string> HashAsync(string secret, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Task.Run(() => Hash(secret), ct);
    }

    public Task<PasswordVerificationResult> VerifyAsync(string secret, string encodedHash, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Task.Run(() => Verify(secret, encodedHash), ct);
    }

    public Task PerformDummyVerificationAsync(string secret, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return Task.Run(() => { _ = Verify(secret, _dummyHash.Value); }, ct);
    }

    private string Hash(string secret)
    {
        Span<byte> salt = stackalloc byte[SaltSize];
        Span<byte> derived = stackalloc byte[HashSize];
        RandomNumberGenerator.Fill(salt);
        try
        {
            Derive(secret, salt, _iterations, derived);
            return string.Concat(
                Prefix,
                _iterations.ToString(CultureInfo.InvariantCulture),
                "$",
                EncodeBase64(salt),
                "$",
                EncodeBase64(derived));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    private PasswordVerificationResult Verify(string secret, string? encodedHash)
    {
        if (!TryParse(encodedHash, out var iterations, out var salt, out var expected))
        {
            return PasswordVerificationResult.UnsupportedFormat;
        }

        var actual = new byte[expected.Length];
        try
        {
            Derive(secret, salt, iterations, actual);
            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                return PasswordVerificationResult.Failed;
            }

            var rehashNeeded = iterations < _iterations || salt.Length != SaltSize || expected.Length != HashSize;
            return rehashNeeded ? PasswordVerificationResult.SucceededRehashNeeded : PasswordVerificationResult.Succeeded;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actual);
            CryptographicOperations.ZeroMemory(expected);
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    private static void Derive(string secret, ReadOnlySpan<byte> salt, int iterations, Span<byte> destination)
    {
        var normalized = secret.Normalize(NormalizationForm.FormC);
        var secretBytes = new byte[Encoding.UTF8.GetByteCount(normalized)];
        try
        {
            Encoding.UTF8.GetBytes(normalized, secretBytes);
            Rfc2898DeriveBytes.Pbkdf2(secretBytes, salt, destination, iterations, HashAlgorithmName.SHA256);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    /// <summary>
    /// Strict parser of <c>$pbkdf2-sha256$v=1$i=N$salt$hash</c>: exact scheme and version, decimal iterations without
    /// sign/leading zeros in 1..<see cref="MaximumIterations"/>, canonical unpadded Base64 with sane lengths.
    /// </summary>
    internal static bool TryParse(string? encoded, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = [];
        hash = [];
        if (string.IsNullOrEmpty(encoded) || !encoded.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = encoded[Prefix.Length..].Split('$');
        if (parts.Length != 3
            || !TryParseIterations(parts[0], out iterations)
            || !TryDecodeBase64(parts[1], MinimumStoredSaltSize, MaximumStoredSaltSize, out salt))
        {
            iterations = 0;
            return false;
        }

        if (!TryDecodeBase64(parts[2], MinimumStoredHashSize, MaximumStoredHashSize, out hash))
        {
            CryptographicOperations.ZeroMemory(salt);
            iterations = 0;
            salt = [];
            return false;
        }

        return true;
    }

    private static bool TryParseIterations(string text, out int iterations)
    {
        iterations = 0;
        if (text.Length is 0 or > 8 || text[0] == '0')
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        iterations = int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        if (iterations > MaximumIterations)
        {
            iterations = 0;
            return false;
        }

        return true;
    }

    private static bool TryDecodeBase64(string text, int minimumBytes, int maximumBytes, out byte[] bytes)
    {
        bytes = [];
        if (text.Length == 0 || text.Length % 4 == 1)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '+' || c == '/'))
            {
                return false;
            }
        }

        var padded = text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '=');
        var buffer = new byte[padded.Length / 4 * 3];
        if (!Convert.TryFromBase64String(padded, buffer, out var written)
            || written < minimumBytes
            || written > maximumBytes)
        {
            return false;
        }

        var decoded = buffer[..written];
        CryptographicOperations.ZeroMemory(buffer);

        // Reject non-canonical encodings (non-zero trailing bits) so one hash has exactly one textual form.
        if (!string.Equals(EncodeBase64(decoded), text, StringComparison.Ordinal))
        {
            CryptographicOperations.ZeroMemory(decoded);
            return false;
        }

        bytes = decoded;
        return true;
    }

    private static string EncodeBase64(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=');
}
