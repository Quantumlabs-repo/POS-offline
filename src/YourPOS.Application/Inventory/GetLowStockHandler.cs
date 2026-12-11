using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Inventory;

/// <summary>Active products at or below their effective minimum (D11); cost follows P5-2.</summary>
internal sealed class GetLowStockHandler(IInventoryQueries queries, IStoreSettings settings, ICurrentUser currentUser)
    : IQueryHandler<GetLowStockQuery, IReadOnlyList<StockLevelDto>>
{
    private readonly IInventoryQueries _queries = queries;
    private readonly IStoreSettings _settings = settings;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<IReadOnlyList<StockLevelDto>>> HandleAsync(GetLowStockQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var defaults = await _settings.GetInventoryDefaultsAsync(ct).ConfigureAwait(false);
        var rows = await _queries.GetLowStockAsync(query.Limit, defaults.DefaultMinStock, CostVisibility.CanSeeCost(_currentUser), ct)
            .ConfigureAwait(false);
        return Result.Success(rows);
    }
}
