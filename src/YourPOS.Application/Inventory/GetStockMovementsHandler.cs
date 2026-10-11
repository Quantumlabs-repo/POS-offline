using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;

namespace YourPOS.Application.Inventory;

/// <summary>The stock ledger, newest first; the unit cost follows P5-2 (P5-7).</summary>
internal sealed class GetStockMovementsHandler(IInventoryQueries queries, ICurrentUser currentUser)
    : IQueryHandler<GetStockMovementsQuery, PagedResult<StockMovementDto>>
{
    private readonly IInventoryQueries _queries = queries;
    private readonly ICurrentUser _currentUser = currentUser;

    public async Task<Result<PagedResult<StockMovementDto>>> HandleAsync(GetStockMovementsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = await _queries.GetMovementsAsync(query, CostVisibility.CanSeeCost(_currentUser), ct).ConfigureAwait(false);
        return Result.Success(page);
    }
}
