using System.Security.Cryptography;

namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>
/// Used outside Windows when the environment is not Development (only possible in tests): DPAPI does not exist, so
/// reading a credential file fails as an unavailable credential rather than a platform crash.
/// </summary>
internal sealed class UnsupportedPlatformSecretProtector : ISecretProtector
{
    public byte[] Protect(byte[] plaintext) => throw new CryptographicException("DPAPI credential storage requires Windows.");

    public byte[] Unprotect(byte[] protectedData) => throw new CryptographicException("DPAPI credential storage requires Windows.");
}
