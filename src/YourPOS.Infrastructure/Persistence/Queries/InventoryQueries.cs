using System.Data.Common;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Infrastructure.Persistence.Queries;

/// <summary>
/// <see cref="IInventoryQueries"/>: read-only, parameterized SQL (ARCHITECTURE §5 "Read side"). SQL text is assembled
/// only from constant fragments; user values are bound parameters. <c>includeCost</c> = false selects no cost column
/// (P5-2): average cost, unit cost and stock value come back null.
/// </summary>
public sealed class InventoryQueries(PosDbContext context) : IInventoryQueries
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<PagedResult<StockLevelDto>> GetStockLevelsAsync(
        GetStockLevelsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var filter = new SqlFilter();
        if (!string.IsNullOrEmpty(query.Term))
        {
            ProductTextMatch.AddNameOrSku(filter, query.Term);
        }

        if (query.CategoryId is { } categoryId)
        {
            filter.Add("p.category_id = @category_id", parameters => parameters.AddWithValue("category_id", NpgsqlDbType.Uuid, categoryId));
        }

        if (!query.IncludeInactive)
        {
            filter.Add("p.is_active");
        }

        if (query.LowStockOnly)
        {
            filter.Add(ProductSummarySql.LowStockCondition);
        }

        var pageSize = Math.Max(query.PageSize, 1);
        var page = Math.Max(query.Page, 1);
        var order = query.LowStockOnly
            ? "(COALESCE(ii.quantity_on_hand, 0) < 0) DESC, COALESCE(ii.quantity_on_hand, 0) - COALESCE(p.min_stock, @default_min_stock) ASC, p.search_name, p.id"
            : "p.search_name, p.id";
        var sql = $"""
            SELECT {StockLevelColumns(includeCost)}
            {ProductSummarySql.From}
            {filter.Where}
            ORDER BY {order}
            LIMIT @limit OFFSET @offset
            """;
        var countSql = $"""
            SELECT count(*)::integer
            {ProductSummarySql.From}
            {filter.Where}
            """;

        var items = await _context.Database.ReadAsync(
            sql,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
                parameters.AddWithValue("limit", NpgsqlDbType.Integer, pageSize);
                parameters.AddWithValue("offset", NpgsqlDbType.Bigint, (long)(page - 1) * pageSize);
            },
            ReadStockLevel,
            ct).ConfigureAwait(false);
        var total = await _context.Database.ScalarAsync<int>(
            countSql,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
            },
            ct).ConfigureAwait(false);
        return new PagedResult<StockLevelDto>(items, total, page, pageSize);
    }

    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(GetStockMovementsQuery query, bool includeCost, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Each filter is added only when present (no "@x IS NULL OR …"), so a product filter is a plain equality that
        // ix_stock_movements_product_id_seq serves together with ORDER BY seq DESC.
        var filter = new SqlFilter();
        if (query.ProductId is { } productId)
        {
            filter.Add("sm.product_id = @product_id", parameters => parameters.AddWithValue("product_id", NpgsqlDbType.Uuid, productId));
        }

        if (query.From is { } from)
        {
            filter.Add("sm.occurred_at >= @from", parameters => parameters.AddWithValue("from", NpgsqlDbType.TimestampTz, from.ToUniversalTime()));
        }

        if (query.To is { } to)
        {
            filter.Add("sm.occurred_at < @to", parameters => parameters.AddWithValue("to", NpgsqlDbType.TimestampTz, to.ToUniversalTime()));
        }

        if (query.Types is { Count: > 0 } types)
        {
            var codes = types.Distinct().Select(EnumCode.ToCode).ToArray();
            filter.Add("sm.movement_type = ANY(@types)",
                parameters => parameters.AddWithValue("types", NpgsqlDbType.Array | NpgsqlDbType.Text, codes));
        }

        var pageSize = Math.Max(query.PageSize, 1);
        var page = Math.Max(query.Page, 1);
        var sql = $"""
            SELECT sm.id, sm.seq, sm.product_id, p.name, sm.movement_type, sm.quantity_change, sm.quantity_after,
                   {(includeCost ? "sm.unit_cost" : "NULL::numeric")}, sm.reason, sm.sale_item_id, sm.purchase_item_id,
                   sm.return_item_id, sm.user_id, u.username, sm.occurred_at
            FROM pos.stock_movements sm
            JOIN pos.products p ON p.id = sm.product_id
            JOIN pos.users u ON u.id = sm.user_id
            {filter.Where}
            ORDER BY sm.seq DESC
            LIMIT @limit OFFSET @offset
            """;
        var countSql = $"""
            SELECT count(*)::integer
            FROM pos.stock_movements sm
            {filter.Where}
            """;

        var items = await _context.Database.ReadAsync(
            sql,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("limit", NpgsqlDbType.Integer, pageSize);
                parameters.AddWithValue("offset", NpgsqlDbType.Bigint, (long)(page - 1) * pageSize);
            },
            reader => new StockMovementDto(
                reader.GetGuid(0),
                reader.GetInt64(1),
                reader.GetGuid(2),
                reader.GetString(3),
                EnumCode.Parse<StockMovementType>(reader.GetString(4)),
                reader.GetDecimal(5),
                reader.GetDecimal(6),
                reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetGuid(9),
                reader.IsDBNull(10) ? null : reader.GetGuid(10),
                reader.IsDBNull(11) ? null : reader.GetGuid(11),
                reader.GetGuid(12),
                reader.GetString(13),
                reader.GetFieldValue<DateTimeOffset>(14)),
            ct).ConfigureAwait(false);
        var total = await _context.Database.ScalarAsync<int>(countSql, filter.Bind, ct).ConfigureAwait(false);
        return new PagedResult<StockMovementDto>(items, total, page, pageSize);
    }

    public async Task<IReadOnlyList<StockLevelDto>> GetLowStockAsync(int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var sql = $"""
            SELECT {StockLevelColumns(includeCost)}
            {ProductSummarySql.From}
            WHERE p.is_active AND {ProductSummarySql.LowStockCondition}
            ORDER BY (COALESCE(ii.quantity_on_hand, 0) < 0) DESC,
                     COALESCE(ii.quantity_on_hand, 0) - COALESCE(p.min_stock, @default_min_stock) ASC,
                     p.search_name, p.id
            LIMIT @limit
            """;
        return await _context.Database.ReadAsync(
            sql,
            parameters =>
            {
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
                parameters.AddWithValue("limit", NpgsqlDbType.Integer, limit);
            },
            ReadStockLevel,
            ct).ConfigureAwait(false);
    }

    /// <summary>Stock value = on hand × average cost, rounded to the money scale (4) in the database; only with cost.</summary>
    private static string StockLevelColumns(bool includeCost) =>
        "p.id, p.name, p.sku, c.name, p.is_active, COALESCE(ii.quantity_on_hand, 0), COALESCE(p.min_stock, @default_min_stock), "
        + (includeCost
            ? "p.average_cost, round(COALESCE(ii.quantity_on_hand, 0) * p.average_cost, 4)"
            : "NULL::numeric, NULL::numeric");

    private static StockLevelDto ReadStockLevel(DbDataReader reader)
    {
        var onHand = reader.GetDecimal(5);
        var effectiveMin = reader.GetDecimal(6);
        return new StockLevelDto(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.GetBoolean(4),
            onHand,
            effectiveMin,
            onHand <= effectiveMin,
            reader.IsDBNull(7) ? null : reader.GetDecimal(7),
            reader.IsDBNull(8) ? null : reader.GetDecimal(8));
    }
}
