namespace YourPOS.Application.Abstractions.Identity;

/// <summary>Outcome of verifying a secret against a stored hash (SECURITY.md §5.1–§5.2).</summary>
public enum PasswordVerificationResult
{
    /// <summary>The secret does not match.</summary>
    Failed,

    /// <summary>The secret matches and the hash uses the current scheme and parameters.</summary>
    Succeeded,

    /// <summary>
    /// The secret matches but the hash must be recomputed with the current parameters (older scheme/version, fewer
    /// iterations, different salt or hash length): rehash-on-login, in the same transaction as the login bookkeeping.
    /// </summary>
    SucceededRehashNeeded,

    /// <summary>
    /// The stored hash uses an unknown scheme or version or is malformed: fail closed (cannot sign in), logged as a
    /// configuration failure, never silently accepted.
    /// </summary>
    UnsupportedFormat,
}

/// <summary>
/// Password and recovery-code hashing (ARCHITECTURE §9.3, SECURITY.md §5.1–§5.2), implemented in Infrastructure:
/// PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte salt, 32-byte output, encoded
/// <c>$pbkdf2-sha256$v=1$i=600000$&lt;salt-b64&gt;$&lt;hash-b64&gt;</c> (Base64 without padding), NFC-normalized UTF-8 input,
/// constant-time comparison. Asynchronous because a verification costs a noticeable fraction of a second: the work
/// runs on the thread pool, never on the UI thread.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>Hashes <paramref name="secret"/> with a fresh random salt and the current parameters.</summary>
    Task<string> HashAsync(string secret, CancellationToken ct);

    /// <summary>Verifies <paramref name="secret"/> against <paramref name="encodedHash"/> in constant time.</summary>
    Task<PasswordVerificationResult> VerifyAsync(string secret, string encodedHash, CancellationToken ct);

    /// <summary>
    /// Performs a verification of the same cost against a fixed dummy hash and discards the result: called for unknown
    /// usernames so that timing does not reveal which usernames exist (SECURITY.md §5.4).
    /// </summary>
    Task PerformDummyVerificationAsync(string secret, CancellationToken ct);
}
