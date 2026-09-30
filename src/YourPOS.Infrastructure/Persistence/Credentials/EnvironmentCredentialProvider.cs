namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>
/// Development-only provider: passwords come from environment variables, never from JSON
/// (<c>YOURPOS_DB_PASSWORD</c> for <c>yourpos_app</c>; <c>YOURPOS_DB_BACKUP_PASSWORD</c>, <c>YOURPOS_DB_OWNER_PASSWORD</c>,
/// <c>YOURPOS_DB_SUPERUSER_PASSWORD</c> for the others). Registered only when the host environment is Development.
/// </summary>
public sealed class EnvironmentCredentialProvider : IDatabaseCredentialProvider
{
    public const string AppPasswordVariable = "YOURPOS_DB_PASSWORD";

    private readonly Func<string, string?> _getVariable;

    public EnvironmentCredentialProvider()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    internal EnvironmentCredentialProvider(Func<string, string?> getVariable)
    {
        _getVariable = getVariable ?? throw new ArgumentNullException(nameof(getVariable));
    }

    public static string VariableFor(DatabaseCredentialKind kind) => kind switch
    {
        DatabaseCredentialKind.App => AppPasswordVariable,
        DatabaseCredentialKind.Backup => "YOURPOS_DB_BACKUP_PASSWORD",
        DatabaseCredentialKind.Owner => "YOURPOS_DB_OWNER_PASSWORD",
        DatabaseCredentialKind.Superuser => "YOURPOS_DB_SUPERUSER_PASSWORD",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public string GetPassword(DatabaseCredentialKind kind)
    {
        var variable = VariableFor(kind);
        var value = _getVariable(variable);
        return string.IsNullOrEmpty(value)
            ? throw new DatabaseCredentialUnavailableException(variable, $"Development database password is not set. Set the environment variable {variable}.")
            : value;
    }
}
