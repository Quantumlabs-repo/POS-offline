using Microsoft.EntityFrameworkCore.Design;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> (migrations add/script, database update). The connection string comes from
/// <c>--connection &lt;value&gt;</c> after <c>--</c>, or <see cref="ConnectionVariable"/>, or — for operations that need no
/// live database, such as <c>migrations add</c> — a password-free local placeholder. Never holds a secret in source.
/// <c>dotnet ef … --connection "…"</c> (the tool option) also works: EF applies it after this factory runs.
/// </summary>
public sealed class DesignTimePosDbContextFactory : IDesignTimeDbContextFactory<PosDbContext>
{
    public const string ConnectionVariable = "YOURPOS_DESIGN_CONNECTION";

    private const string Placeholder = "Host=localhost;Port=5432;Database=yourpos;Username=yourpos_owner";

    public PosDbContext CreateDbContext(string[] args)
    {
        var connectionString = FromArguments(args)
            ?? Environment.GetEnvironmentVariable(ConnectionVariable)
            ?? Placeholder;
        return new PosDbContext(PosDbContextOptions.Create(connectionString));
    }

    private static string? FromArguments(string[]? args)
    {
        if (args is null)
        {
            return null;
        }

        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--connection", StringComparison.Ordinal))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
