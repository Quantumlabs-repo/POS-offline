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

    /// <summary>
    /// The <c>CONNECTION LIMIT</c> that <c>roles-bootstrap.sql</c> (and the Phase 18 installer) gives <c>yourpos_app</c>.
    /// The pool must stay strictly below it so that the headless scheduled-backup process (which writes its audit row as
    /// <c>yourpos_app</c>, DATABASE.md §15) and a maintenance session can still connect while the POS pool is full;
    /// a pool at or above the limit would surface as SQLSTATE 53300 "too many connections", which looks like an outage.
    /// Change both places together.
    /// </summary>
    public const int ApplicationRoleConnectionLimit = 10;

    /// <summary>Upper bound of the physical connections the POS keeps; must be below <see cref="ApplicationRoleConnectionLimit"/>.</summary>
    public int MaxPoolSize { get; set; } = 8;

    /// <summary>
    /// Server-side <c>lock_timeout</c> applied to every app session: a row lock (<c>FOR UPDATE</c>, D2) that cannot be
    /// acquired within this time fails with SQLSTATE 55P03 (translated to a Conflict) instead of freezing the checkout
    /// behind a stuck transaction. Must be shorter than <see cref="CommandTimeoutSeconds"/> so the lock error, not a
    /// client-side command timeout, reports the cause.
    /// </summary>
    public int LockTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// Server-side <c>idle_in_transaction_session_timeout</c> applied to every app session: a transaction left open and
    /// idle (a hung UI thread, a debugger) is ended by the server after this time, releasing its row locks and the
    /// gapless counter row (DATABASE.md §6) instead of blocking every later sale. Business transactions are short, so
    /// this never fires in normal operation.
    /// </summary>
    public int IdleInTransactionTimeoutSeconds { get; set; } = 60;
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

        if (options.MaxPoolSize < 1 || options.MaxPoolSize >= DatabaseOptions.ApplicationRoleConnectionLimit)
        {
            failures.Add(OptionsFailure.For($"{s}:MaxPoolSize",
                $"must be between 1 and {DatabaseOptions.ApplicationRoleConnectionLimit - 1} (below the yourpos_app connection limit of {DatabaseOptions.ApplicationRoleConnectionLimit})."));
        }

        if (options.LockTimeoutSeconds is < 1 or > 600)
        {
            failures.Add(OptionsFailure.For($"{s}:LockTimeoutSeconds", "must be between 1 and 600."));
        }
        else if (options.LockTimeoutSeconds >= options.CommandTimeoutSeconds)
        {
            failures.Add(OptionsFailure.For($"{s}:LockTimeoutSeconds", "must be shorter than CommandTimeoutSeconds."));
        }

        if (options.IdleInTransactionTimeoutSeconds is < 1 or > 3600)
        {
            failures.Add(OptionsFailure.For($"{s}:IdleInTransactionTimeoutSeconds", "must be between 1 and 3600."));
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
