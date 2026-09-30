using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>
/// The versioned <c>*.cred</c> layout (SECURITY.md §10: "a small versioned header (format version, created-at)"):
/// <code>
/// offset 0  4 bytes  magic "YPCR"
/// offset 4  1 byte   format version (1)
/// offset 5  8 bytes  created-at, Unix milliseconds UTC, little-endian
/// offset 13 …        protected blob (DPAPI LocalMachine) of the UTF-8 password
/// </code>
/// Written by the installer and <c>rotate-credentials</c> (Phase 18) through <see cref="Encode"/>; read by the app.
/// </summary>
public static class CredentialFileFormat
{
    public const byte CurrentVersion = 1;
    private const int HeaderLength = 13;
    private static readonly byte[] Magic = "YPCR"u8.ToArray();
    private static readonly long UnixMsMin = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();
    private static readonly long UnixMsMax = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    public static byte[] Encode(string password, DateTimeOffset createdAt, ISecretProtector protector)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(protector);

        var plaintext = Encoding.UTF8.GetBytes(password);
        try
        {
            var blob = protector.Protect(plaintext);
            var result = new byte[HeaderLength + blob.Length];
            Magic.CopyTo(result, 0);
            result[4] = CurrentVersion;
            BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(5, 8), createdAt.ToUnixTimeMilliseconds());
            blob.CopyTo(result, HeaderLength);
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <exception cref="FormatException">The header is missing, unknown or corrupt, or the payload is empty.</exception>
    public static (string Password, DateTimeOffset CreatedAt) Decode(ReadOnlySpan<byte> file, ISecretProtector protector)
    {
        ArgumentNullException.ThrowIfNull(protector);

        if (file.Length <= HeaderLength || !file[..4].SequenceEqual(Magic))
        {
            throw new FormatException("Not a YourPOS credential file.");
        }

        if (file[4] != CurrentVersion)
        {
            throw new FormatException("Unsupported credential file version.");
        }

        var createdAtMs = BinaryPrimitives.ReadInt64LittleEndian(file.Slice(5, 8));
        if (createdAtMs < UnixMsMin || createdAtMs > UnixMsMax)
        {
            throw new FormatException("Corrupt credential file header.");
        }

        var createdAt = DateTimeOffset.FromUnixTimeMilliseconds(createdAtMs);
        var plaintext = protector.Unprotect(file[HeaderLength..].ToArray());
        try
        {
            var password = Encoding.UTF8.GetString(plaintext);
            return password.Length == 0 ? throw new FormatException("Empty credential.") : (password, createdAt);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
