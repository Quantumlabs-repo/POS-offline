using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Catalog;

/// <summary>The Products list: the term is search-normalized here (null when blank); cost follows P5-2.</summary>
internal sealed class ListProductsHandler(ICatalogQueries queries, IStoreSettings settings, ICurrentUser currentUser)
    : IQueryHandler<ListProductsQuery, PagedResult<ProductSummaryDto>>
{
    private readonly ICatalogQueries _queries = queries;
    private readonly IStoreSettings _settings = settings;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<PagedResult<ProductSummaryDto>>> HandleAsync(ListProductsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var defaults = await _settings.GetInventoryDefaultsAsync(ct).ConfigureAwait(false);
        var page = await _queries.ListAsync(
            query with { Term = CatalogInput.NormalizeTerm(query.Term) },
            defaults.DefaultMinStock,
            CostVisibility.CanSeeCost(_currentUser),
            ct).ConfigureAwait(false);
        return Result.Success(page);
    }
}
