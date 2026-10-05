using Microsoft.EntityFrameworkCore;
using Npgsql;
using YourPOS.Infrastructure.Persistence.Interceptors;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// The one place the <see cref="PosDbContext"/> options are defined, shared by the runtime (app role, Npgsql data
/// source), the schema deployer (owner role, connection string) and the design-time factory, so every path builds the
/// same model and migrations configuration.
/// </summary>
public static class PosDbContextOptions
{
    /// <summary>Runtime: the app role's data source (password supplied per physical connection, never in the string).</summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(dataSource);
        return Common(builder.UseNpgsql(dataSource, ConfigureNpgsql));
    }

    /// <summary>Owner-role tools (migrations, deployer) and design time.</summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        return Common(builder.UseNpgsql(connectionString, ConfigureNpgsql));
    }

    public static DbContextOptions<PosDbContext> Create(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<PosDbContext>();
        Configure(builder, connectionString);
        return builder.Options;
    }

    private static void ConfigureNpgsql(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder npgsql)
    {
        npgsql.MigrationsAssembly(typeof(PosDbContext).Assembly.GetName().Name);
        npgsql.MigrationsHistoryTable(PosDbContext.MigrationsHistoryTable, PosDbContext.Schema);

        // No EnableRetryOnFailure: retrying a half-done financial command is never safe (ARCHITECTURE §5). A transient
        // failure surfaces as DatabaseUnavailable and the user retries the whole command.
    }

    private static DbContextOptionsBuilder Common(DbContextOptionsBuilder builder)
        => builder
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(ImmutableEntityInterceptor.Instance);

    // EnableSensitiveDataLogging / EnableDetailedErrors are deliberately never called (SECURITY.md §11).
}
