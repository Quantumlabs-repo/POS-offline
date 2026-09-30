using Microsoft.Extensions.Options;
using Npgsql;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Logging;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// Builds Npgsql connection strings in memory from <see cref="DatabaseOptions"/> plus a credential (SECURITY.md §10).
/// They are never written to disk or logs; use <see cref="Describe"/> for a password-free form.
/// Phase 2's DbContext/data source consumes <see cref="Build"/>.
/// </summary>
public sealed class NpgsqlConnectionStringFactory(IOptionsMonitor<DatabaseOptions> options, IDatabaseCredentialProvider credentials)
{
    public const string ApplicationName = "YourPOS";

    private readonly IOptionsMonitor<DatabaseOptions> _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly IDatabaseCredentialProvider _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));

    /// <summary>The full connection string, including the password. Never log it.</summary>
    public string Build(DatabaseCredentialKind kind = DatabaseCredentialKind.App)
    {
        var builder = CreateBuilder(_options.CurrentValue);
        builder.Password = _credentials.GetPassword(kind);
        return builder.ConnectionString;
    }

    /// <summary>The connection target without any credential, safe to log.</summary>
    public string Describe() => ConnectionStringRedactor.Redact(CreateBuilder(_options.CurrentValue).ConnectionString);

    internal static NpgsqlConnectionStringBuilder CreateBuilder(DatabaseOptions options) => new()
    {
        Host = options.Host,
        Port = options.Port,
        Database = options.Database,
        Username = options.Username,
        Timeout = options.ConnectTimeoutSeconds,
        CommandTimeout = options.CommandTimeoutSeconds,
        MaxPoolSize = options.MaxPoolSize,
        Pooling = true,
        ApplicationName = ApplicationName,

        // Timestamps are UTC end to end (DATABASE.md §14 startup check verifies the session TimeZone).
        Timezone = "UTC",

        // Loopback only; the instance runs with ssl = off (SECURITY.md §9.1).
        SslMode = SslMode.Disable,

        // Never let server error detail (which can include values) into exceptions or logs (SECURITY.md §11).
        IncludeErrorDetail = false,
        PersistSecurityInfo = false,
    };
}

/// <summary>Opens connections for the app role. Phase 2 adds the EF Core DbContext on top of the same factory.</summary>
public interface IDatabaseConnectionFactory
{
    NpgsqlConnection CreateConnection();
}

public sealed class DatabaseConnectionFactory(NpgsqlConnectionStringFactory connectionStrings) : IDatabaseConnectionFactory
{
    private readonly NpgsqlConnectionStringFactory _connectionStrings = connectionStrings ?? throw new ArgumentNullException(nameof(connectionStrings));

    public NpgsqlConnection CreateConnection() => new(_connectionStrings.Build(DatabaseCredentialKind.App));
}
