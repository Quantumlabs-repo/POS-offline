using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Inventory;

/// <summary>Stock levels: the term is search-normalized here (null when blank); cost and stock value follow P5-2.</summary>
internal sealed class GetStockLevelsHandler(IInventoryQueries queries, IStoreSettings settings, ICurrentUser currentUser)
    : IQueryHandler<GetStockLevelsQuery, PagedResult<StockLevelDto>>
{
    private readonly IInventoryQueries _queries = queries;
    private readonly IStoreSettings _settings = settings;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<PagedResult<StockLevelDto>>> HandleAsync(GetStockLevelsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var defaults = await _settings.GetInventoryDefaultsAsync(ct).ConfigureAwait(false);
        var page = await _queries.GetStockLevelsAsync(
            query with { Term = CatalogInput.NormalizeTerm(query.Term) },
            defaults.DefaultMinStock,
            CostVisibility.CanSeeCost(_currentUser),
            ct).ConfigureAwait(false);
        return Result.Success(page);
    }
}
