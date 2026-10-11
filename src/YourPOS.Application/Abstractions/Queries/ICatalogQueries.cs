using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Abstractions.Queries;

/// <summary>
/// Read side of the catalog (ARCHITECTURE §5 "Read side"): AsNoTracking projections / parameterized SQL in
/// Infrastructure, returning DTOs. <c>includeCost</c> = false must not even select the cost (P5-2).
/// </summary>
public interface ICatalogQueries
{
    /// <summary>Exact barcode match (<c>ux_barcodes_code</c>); null when unknown.</summary>
    Task<ProductLookupDto?> FindByBarcodeAsync(BarcodeValue code, CancellationToken ct);

    /// <summary>
    /// <paramref name="normalizedTerm"/> is <c>SearchTextNormalizer.Normalize(term)</c> (non-empty); <paramref name="rawTerm"/>
    /// is the trimmed input, used for the exact barcode and SKU matches.
    /// </summary>
    Task<IReadOnlyList<ProductSummaryDto>> SearchAsync(
        string normalizedTerm, string rawTerm, bool includeInactive, int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct);

    Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, Quantity defaultMinStock, bool includeCost, CancellationToken ct);

    /// <summary><paramref name="query"/>.Term, when present, is already normalized by the handler.</summary>
    Task<PagedResult<ProductSummaryDto>> ListAsync(ListProductsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct);

    Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(bool includeInactive, CancellationToken ct);
}
