using Microsoft.Extensions.Options;
using Npgsql;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Logging;
using YourPOS.Infrastructure.Persistence.Credentials;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// Builds the app-role Npgsql data source from <see cref="DatabaseOptions"/> plus a credential (SECURITY.md §10). No
/// password-bearing connection string is ever materialized: the data source asks the credential provider when a
/// physical connection opens. Use <see cref="Describe"/> for a loggable form. Owner-role tooling (deployer,
/// provisioner) receives its own connection string from its caller and never goes through this factory.
/// </summary>
public sealed class NpgsqlConnectionStringFactory(IOptionsMonitor<DatabaseOptions> options, IDatabaseCredentialProvider credentials)
{
    public const string ApplicationName = "YourPOS";

    private readonly IOptionsMonitor<DatabaseOptions> _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly IDatabaseCredentialProvider _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));

    /// <summary>The connection target without any credential, safe to log.</summary>
    public string Describe() => ConnectionStringRedactor.Redact(CreateBuilder(_options.CurrentValue).ConnectionString);

    /// <summary>
    /// The pooled data source behind the runtime DbContext. Its connection string carries no password: the credential is
    /// read from <see cref="IDatabaseCredentialProvider"/> when a physical connection opens, so resolving the container
    /// never needs the secret, and a missing credential surfaces as <see cref="DatabaseCredentialUnavailableException"/>
    /// on first use (→ ConfigurationFailure).
    /// </summary>
    public NpgsqlDataSource CreateDataSource(Microsoft.Extensions.Logging.ILoggerFactory? loggerFactory, DatabaseCredentialKind kind = DatabaseCredentialKind.App)
    {
        var builder = new NpgsqlDataSourceBuilder(CreateBuilder(_options.CurrentValue).ConnectionString);
        builder.UsePasswordProvider(
            _ => _credentials.GetPassword(kind),
            (_, _) => ValueTask.FromResult(_credentials.GetPassword(kind)));
        if (loggerFactory is not null)
        {
            // Parameter logging stays off (the default): values never reach the log (SECURITY.md §12).
            builder.UseLoggerFactory(loggerFactory);
        }

        return builder.Build();
    }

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

        // Session timeouts sent in the startup packet, so they are the session defaults of every pooled physical
        // connection and survive the DISCARD ALL reset on return to the pool (review B8, DatabaseOptions docs).
        Options = SessionOptions(options),
    };

    /// <summary>The PostgreSQL <c>options</c> startup parameter: <c>lock_timeout</c> and <c>idle_in_transaction_session_timeout</c> in ms.</summary>
    internal static string SessionOptions(DatabaseOptions options)
        => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"-c lock_timeout={options.LockTimeoutSeconds * 1000} -c idle_in_transaction_session_timeout={options.IdleInTransactionTimeoutSeconds * 1000}");
}
