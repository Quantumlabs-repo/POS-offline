using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using YourPOS.Infrastructure.Persistence;

namespace YourPOS.Infrastructure.Tests.Persistence;

/// <summary>A <see cref="PosDbContext"/> that never connects (unreachable loopback port): for model and change-tracker tests.</summary>
internal static class OfflineContext
{
    public const string ConnectionString = "Host=127.0.0.1;Port=1;Database=yourpos;Username=yourpos_app;Password=unused;Timeout=1";

    public static PosDbContext Create() => new(PosDbContextOptions.Create(ConnectionString));

    /// <summary>The design-time model (keeps check constraints and other migration-only annotations).</summary>
    public static IModel DesignTimeModel()
    {
        using var context = Create();
        return context.GetService<IDesignTimeModel>().Model;
    }
}
