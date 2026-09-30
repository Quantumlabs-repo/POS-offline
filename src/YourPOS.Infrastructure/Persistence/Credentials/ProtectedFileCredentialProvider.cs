using System.Security.Cryptography;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>
/// Production provider: reads <c>%ProgramData%\YourPOS\config\db-*.cred</c> (SECURITY.md §10) through an
/// <see cref="ISecretProtector"/> (DPAPI on Windows). Reads on every call so a credential rotation needs no restart;
/// the connection pool keys on the resulting connection string.
/// </summary>
public sealed class ProtectedFileCredentialProvider(YourPosPaths paths, ISecretProtector protector) : IDatabaseCredentialProvider
{
    private readonly YourPosPaths _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    private readonly ISecretProtector _protector = protector ?? throw new ArgumentNullException(nameof(protector));

    public string GetPassword(DatabaseCredentialKind kind)
    {
        var fileName = DatabaseCredentialFiles.FileNameFor(kind);
        var path = Path.Combine(_paths.ConfigDirectory, fileName);

        try
        {
            return CredentialFileFormat.Decode(File.ReadAllBytes(path), _protector).Password;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or CryptographicException)
        {
            throw new DatabaseCredentialUnavailableException(
                fileName, $"The database credential file '{fileName}' is missing, unreadable or corrupt. Run the installer's Repair.", ex);
        }
    }
}
