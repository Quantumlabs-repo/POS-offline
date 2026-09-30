using Microsoft.Extensions.Options;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Database connection target (ARCHITECTURE §12). Written by the installer to <c>config\connection.json</c>.
/// Deliberately has no password: credentials come from <see cref="Persistence.Credentials.IDatabaseCredentialProvider"/>
/// (SECURITY.md §10) and are never read from JSON.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string Host { get; set; } = "localhost";

    /// <summary>The installer may choose 5433–5499 when 5432 is taken (DEPLOYMENT.md §5.3).</summary>
    public int Port { get; set; } = 5432;

    public string Database { get; set; } = "yourpos";

    public string Username { get; set; } = "yourpos_app";

    /// <summary>Connection-open timeout. The startup health check expects a connection within 5 s (DATABASE.md §14).</summary>
    public int ConnectTimeoutSeconds { get; set; } = 5;

    public int CommandTimeoutSeconds { get; set; } = 30;

    public int MaxPoolSize { get; set; } = 20;
}

internal sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        const string s = DatabaseOptions.SectionName;

        if (string.IsNullOrWhiteSpace(options.Host))
        {
            failures.Add(OptionsFailure.For($"{s}:Host", "is required."));
        }

        if (options.Port is < 1 or > 65535)
        {
            failures.Add(OptionsFailure.For($"{s}:Port", "must be between 1 and 65535."));
        }

        if (string.IsNullOrWhiteSpace(options.Database))
        {
            failures.Add(OptionsFailure.For($"{s}:Database", "is required."));
        }

        if (string.IsNullOrWhiteSpace(options.Username))
        {
            failures.Add(OptionsFailure.For($"{s}:Username", "is required."));
        }

        if (options.ConnectTimeoutSeconds is < 1 or > 120)
        {
            failures.Add(OptionsFailure.For($"{s}:ConnectTimeoutSeconds", "must be between 1 and 120."));
        }

        if (options.CommandTimeoutSeconds is < 1 or > 3600)
        {
            failures.Add(OptionsFailure.For($"{s}:CommandTimeoutSeconds", "must be between 1 and 3600."));
        }

        if (options.MaxPoolSize is < 1 or > 200)
        {
            failures.Add(OptionsFailure.For($"{s}:MaxPoolSize", "must be between 1 and 200."));
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
