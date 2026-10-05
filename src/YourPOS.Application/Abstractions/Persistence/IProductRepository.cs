using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The Product aggregate (with its barcodes) over the scoped unit of work (ARCHITECTURE §5). Loaded products are
/// tracked; changes are persisted by the command's single <see cref="IUnitOfWork.SaveChangesAsync"/>. Concurrent
/// edits are detected through the <c>xmin</c> token (DATABASE.md §2.7) and surface as a Conflict.
/// Reads return current database values for products the scope already tracks without changes (they are refreshed), so
/// a read made after the D2 inventory lock never yields a stale price or <c>average_cost</c> (review B2); a product with
/// a pending change is returned as is and is protected by its <c>xmin</c> token when saved.
/// </summary>
public interface IProductRepository
{
    /// <summary>The product with its barcodes, or null.</summary>
    Task<Product?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>The products with these ids (with barcodes); missing ids are simply absent from the result.</summary>
    Task<IReadOnlyList<Product>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>
    /// True when another product (any state) already uses <paramref name="sku"/>, compared case-insensitively like
    /// <c>ux_products_sku_ci</c>. <paramref name="excludingId"/> skips the product being edited.
    /// </summary>
    Task<bool> SkuExistsAsync(Sku sku, Guid? excludingId, CancellationToken ct);

    /// <summary>True when any product already has this barcode (<c>ux_barcodes_code</c>, exact match).</summary>
    Task<bool> BarcodeExistsAsync(BarcodeValue value, CancellationToken ct);

    void Add(Product product);
}
