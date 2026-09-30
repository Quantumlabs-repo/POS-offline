namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>
/// Supplies PostgreSQL role passwords (SECURITY.md §10). Production reads DPAPI-protected <c>*.cred</c> files;
/// Development reads environment variables. Passwords are never read from JSON configuration and never logged.
/// </summary>
public interface IDatabaseCredentialProvider
{
    /// <exception cref="DatabaseCredentialUnavailableException">The credential is missing or unreadable.</exception>
    string GetPassword(DatabaseCredentialKind kind);
}

/// <summary>
/// A database credential is missing, unreadable or corrupt (translated to <c>ConfigurationFailure</c>).
/// The message names the credential (file or variable), never its content.
/// </summary>
public sealed class DatabaseCredentialUnavailableException : Exception
{
    public DatabaseCredentialUnavailableException()
    {
        CredentialName = string.Empty;
    }

    public DatabaseCredentialUnavailableException(string message)
        : base(message)
    {
        CredentialName = string.Empty;
    }

    public DatabaseCredentialUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
        CredentialName = string.Empty;
    }

    public DatabaseCredentialUnavailableException(string credentialName, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        CredentialName = credentialName;
    }

    /// <summary>File name or environment-variable name, for diagnostics.</summary>
    public string CredentialName { get; }
}
