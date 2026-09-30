using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>Protects/unprotects credential bytes. Production: DPAPI LocalMachine. Linux tests use a fake.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] plaintext);

    byte[] Unprotect(byte[] protectedData);
}

/// <summary>
/// DPAPI with <see cref="DataProtectionScope.LocalMachine"/> plus a fixed app-specific entropy (SECURITY.md §10: domain
/// separation, not a secret). The NTFS ACL on each file is the real access control.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.ASCII.GetBytes("YourPOS/db-credential/v1");

    public byte[] Protect(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.LocalMachine);
    }

    public byte[] Unprotect(byte[] protectedData)
    {
        ArgumentNullException.ThrowIfNull(protectedData);
        return ProtectedData.Unprotect(protectedData, Entropy, DataProtectionScope.LocalMachine);
    }
}
