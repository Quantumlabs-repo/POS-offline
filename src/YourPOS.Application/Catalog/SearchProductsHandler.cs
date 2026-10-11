using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Catalog;

/// <summary>Arabic-aware product search (U1, N3). A blank term, or one that normalizes to nothing, returns no rows without a query.</summary>
internal sealed class SearchProductsHandler(ICatalogQueries queries, IStoreSettings settings, ICurrentUser currentUser)
    : IQueryHandler<SearchProductsQuery, IReadOnlyList<ProductSummaryDto>>
{
    private readonly ICatalogQueries _queries = queries;
    private readonly IStoreSettings _settings = settings;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<IReadOnlyList<ProductSummaryDto>>> HandleAsync(SearchProductsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var normalized = CatalogInput.NormalizeTerm(query.Term);
        if (normalized is null)
        {
            return Result.Success<IReadOnlyList<ProductSummaryDto>>([]);
        }

        var defaults = await _settings.GetInventoryDefaultsAsync(ct).ConfigureAwait(false);
        var rows = await _queries.SearchAsync(
            normalized,
            query.Term.Trim(),
            query.IncludeInactive,
            query.Limit,
            defaults.DefaultMinStock,
            CostVisibility.CanSeeCost(_currentUser),
            ct).ConfigureAwait(false);
        return Result.Success(rows);
    }
}
