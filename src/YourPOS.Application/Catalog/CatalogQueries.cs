using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

/// <summary>
/// The checkout hot path (N2: ≤ 20 ms p95 at 50k products): exact match of the normalized barcode on <c>ux_barcodes_code</c>.
/// Unknown barcode → NotFound <c>Catalog.UnknownBarcode</c>; malformed input → Validation <c>Catalog.InvalidBarcode</c>.
/// Inactive products ARE returned (with <c>IsActive = false</c>) so the caller can say "inactive" instead of "unknown".
/// </summary>
[RequiresPermission(PermissionCodes.ProductsView)]
public sealed record FindProductByBarcodeQuery(string Code) : IQuery<ProductLookupDto>;

/// <summary>
/// Arabic-aware product search (U1, N3: ≤ 200 ms p95 at 50k): the term is normalized with <c>SearchTextNormalizer</c>
/// and matched as a substring of <c>search_name</c> (trigram index), of the SKU (case-insensitive, trigram index), or
/// exactly as a barcode. Ranking: exact barcode, exact SKU, name prefix, then other matches by name. Blank term →
/// empty result. <paramref name="Limit"/> 1–<see cref="Paging.MaxPageSize"/>.
/// </summary>
[RequiresPermission(PermissionCodes.ProductsView)]
public sealed record SearchProductsQuery(string Term, bool IncludeInactive = false, int Limit = 25) : IQuery<IReadOnlyList<ProductSummaryDto>>;

/// <summary>The product with barcodes, category, stock and (cost-visible users only, P5-2) the average cost.</summary>
[RequiresPermission(PermissionCodes.ProductsView)]
public sealed record GetProductDetailsQuery(Guid ProductId) : IQuery<ProductDetailsDto>;

/// <summary>Product list with filter, sort and paging (Products screen). Cost columns follow P5-2.</summary>
[RequiresPermission(PermissionCodes.ProductsView)]
public sealed record ListProductsQuery(
    string? Term = null,
    Guid? CategoryId = null,
    ProductStatusFilter Status = ProductStatusFilter.Active,
    bool LowStockOnly = false,
    ProductSortField SortBy = ProductSortField.Name,
    SortDirection Direction = SortDirection.Ascending,
    int Page = 1,
    int PageSize = Paging.DefaultPageSize) : IQuery<PagedResult<ProductSummaryDto>>;

/// <summary>All categories (name order), with their product counts.</summary>
[RequiresPermission(PermissionCodes.ProductsView)]
public sealed record ListCategoriesQuery(bool IncludeInactive = true) : IQuery<IReadOnlyList<CategoryDto>>;

public enum ProductStatusFilter
{
    Active,
    Inactive,
    All,
}

public enum ProductSortField
{
    Name,
    Sku,
    SalePrice,
    QuantityOnHand,
    UpdatedAt,
}
