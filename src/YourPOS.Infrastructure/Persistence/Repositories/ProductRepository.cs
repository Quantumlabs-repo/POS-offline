using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="IProductRepository"/> over the scoped context (ARCHITECTURE §5).</summary>
/// <remarks>
/// Reads never hand out a stale snapshot of a product the scope already tracks (review B2): EF Core identity resolution
/// would otherwise return the instance loaded earlier in the command, before the D2 inventory lock, with its old
/// <c>average_cost</c> and price, which a posting copies into history (<c>sale_items.unit_cost</c>). Tracked
/// <see cref="EntityState.Unchanged"/> products are therefore refreshed from the database (lossless: they carry no
/// change). Products with a pending change (Added, Modified, Deleted) are returned as they are, because refreshing would
/// discard the command's own edit; their <c>xmin</c> token makes SaveChanges fail with a Conflict if the row changed
/// underneath (DATABASE.md §2.7). Only the product row is refreshed; already-tracked barcodes are not (they carry no
/// price or cost).
/// </remarks>
public sealed class ProductRepository(PosDbContext context) : IProductRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<Product?> GetAsync(Guid id, CancellationToken ct)
    {
        var stale = UnchangedTracked([id]);
        var product = await _context.Products.Include(product => product.Barcodes)
            .SingleOrDefaultAsync(product => product.Id == id, ct).ConfigureAwait(false);
        await RefreshAsync(stale, ct).ConfigureAwait(false);
        return product;
    }

    public async Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var distinct = ids.Distinct().ToArray();
        var stale = UnchangedTracked(distinct);
        var products = await _context.Products.Include(product => product.Barcodes)
            .Where(product => distinct.Contains(product.Id))
            .AsSplitQuery()
            .ToListAsync(ct).ConfigureAwait(false);
        await RefreshAsync(stale, ct).ConfigureAwait(false);
        return products;
    }

    public async Task<bool> SkuExistsAsync(Sku sku, Guid? excludingId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sku.Value, nameof(sku));

        // lower(sku) = lower(@sku) is served by ux_products_sku_ci (DATABASE.md §3.1).
        var exists = await _context.Database.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pos.products WHERE lower(sku) = lower(@sku) AND (@excluding::uuid IS NULL OR id <> @excluding::uuid))",
            parameters =>
            {
                parameters.AddWithValue("sku", NpgsqlDbType.Text, sku.Value);
                parameters.AddWithValue("excluding", NpgsqlDbType.Uuid, (object?)excludingId ?? DBNull.Value);
            },
            ct).ConfigureAwait(false);
        return exists;
    }

    public Task<bool> BarcodeExistsAsync(BarcodeValue value, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(value.Value, nameof(value));
        return _context.Barcodes.AnyAsync(barcode => barcode.Code == value, ct);
    }

    public void Add(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        _context.Products.Add(product);
    }

    private List<EntityEntry<Product>> UnchangedTracked(IReadOnlyCollection<Guid> ids)
    {
        var requested = ids.ToHashSet();
        return _context.ChangeTracker.Entries<Product>()
            .Where(entry => entry.State == EntityState.Unchanged && requested.Contains(entry.Entity.Id))
            .ToList();
    }

    private static async Task RefreshAsync(List<EntityEntry<Product>> entries, CancellationToken ct)
    {
        foreach (var entry in entries)
        {
            await entry.ReloadAsync(ct).ConfigureAwait(false);
        }
    }
}
