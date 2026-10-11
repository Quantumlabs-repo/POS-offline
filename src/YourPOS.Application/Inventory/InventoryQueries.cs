using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Inventory;

/// <summary>Stock levels (filter + paging). Cost and stock value follow P5-2 (null for users who may not see cost).</summary>
[RequiresPermission(PermissionCodes.InventoryView)]
public sealed record GetStockLevelsQuery(
    string? Term = null,
    Guid? CategoryId = null,
    bool IncludeInactive = false,
    int Page = 1,
    int PageSize = Paging.DefaultPageSize,
    bool LowStockOnly = false) : IQuery<PagedResult<StockLevelDto>>;

/// <summary>
/// The stock ledger, newest first (by <c>seq</c>, R13), optionally for one product, a date range [From, To) and movement
/// types. Unit cost follows P5-2.
/// </summary>
[RequiresPermission(PermissionCodes.InventoryView)]
public sealed record GetStockMovementsQuery(
    Guid? ProductId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    IReadOnlyList<StockMovementType>? Types = null,
    int Page = 1,
    int PageSize = Paging.DefaultPageSize) : IQuery<PagedResult<StockMovementDto>>;

/// <summary>
/// Active products at or below their effective minimum (own <c>min_stock</c> or the store default, D11), negative stock
/// first, then by shortfall. <paramref name="Limit"/> 1–<see cref="Paging.MaxPageSize"/>.
/// </summary>
[RequiresPermission(PermissionCodes.InventoryView)]
public sealed record GetLowStockQuery(int Limit = Paging.DefaultPageSize) : IQuery<IReadOnlyList<StockLevelDto>>;

public sealed record StockLevelDto(
    Guid ProductId,
    string Name,
    string? Sku,
    string? CategoryName,
    bool IsActive,
    decimal QuantityOnHand,
    decimal EffectiveMinStock,
    bool IsLowStock,
    decimal? AverageCost,
    decimal? StockValue);

public sealed record StockMovementDto(
    Guid MovementId,
    long Seq,
    Guid ProductId,
    string ProductName,
    StockMovementType MovementType,
    decimal QuantityChange,
    decimal QuantityAfter,
    decimal? UnitCost,
    string? Reason,
    Guid? SaleItemId,
    Guid? PurchaseItemId,
    Guid? ReturnItemId,
    Guid UserId,
    string Username,
    DateTimeOffset OccurredAt);
