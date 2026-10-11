using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Abstractions.Queries;

/// <summary>Read side of inventory (AsNoTracking / parameterized SQL in Infrastructure). <c>includeCost</c> = false selects no cost (P5-2).</summary>
public interface IInventoryQueries
{
    /// <summary><paramref name="query"/>.Term, when present, is already normalized by the handler.</summary>
    Task<PagedResult<StockLevelDto>> GetStockLevelsAsync(GetStockLevelsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct);

    Task<PagedResult<StockMovementDto>> GetMovementsAsync(GetStockMovementsQuery query, bool includeCost, CancellationToken ct);

    Task<IReadOnlyList<StockLevelDto>> GetLowStockAsync(int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct);
}
