using System.Data.Common;
using System.Text;
using Npgsql;
using NpgsqlTypes;
using YourPOS.Application.Abstractions.Queries;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Queries;

/// <summary>
/// <see cref="ICatalogQueries"/>: read-only, parameterized SQL over the scoped context's connection (ARCHITECTURE §5
/// "Read side"; raw SQL only in Infrastructure, SECURITY.md §11). Nothing is tracked. SQL text is assembled only from
/// constant fragments; every user value is a bound parameter. With <c>includeCost</c> = false the cost column is not
/// selected at all (<c>NULL::numeric</c> in its place, P5-2).
/// </summary>
public sealed class CatalogQueries(PosDbContext context) : ICatalogQueries
{
    /// <summary>
    /// The checkout scan (N2): one round trip, one equality probe of <c>ux_barcodes_code</c>, then primary-key joins.
    /// Plain SQL (no EF query compilation per call). Inactive products are returned; the handler reports them.
    /// </summary>
    internal const string BarcodeSql = """
        SELECT p.id, p.name, p.sku, b.code, p.sale_unit, p.sale_price, p.tax_rate_percent, p.is_active,
               COALESCE(ii.quantity_on_hand, 0)
        FROM pos.barcodes b
        JOIN pos.products p ON p.id = b.product_id
        LEFT JOIN pos.inventory_items ii ON ii.product_id = p.id
        WHERE b.code = @code
        """;

    /// <summary>
    /// The product search (N3). Each candidate branch is served by its own index (BitmapOr is impossible across the
    /// barcode table, so the branches are a UNION): <c>ix_products_search_name_trgm</c>, <c>ix_products_sku_trgm</c> and
    /// <c>ux_barcodes_code</c>. Only the (small) candidate set is joined, ranked and sorted. See
    /// <see cref="ProductTextMatch"/> for the patterns.
    /// </summary>
    internal static readonly string SearchSqlWithCost = SearchSql(includeCost: true);

    internal static readonly string SearchSqlWithoutCost = SearchSql(includeCost: false);

    private static readonly string DetailsSqlWithCost = DetailsSql(includeCost: true);

    private static readonly string DetailsSqlWithoutCost = DetailsSql(includeCost: false);

    private const string CategoriesSql = """
        SELECT c.id, c.name, c.is_active,
               (SELECT count(*) FROM pos.products p WHERE p.category_id = c.id)::integer
        FROM pos.categories c
        WHERE @include_inactive OR c.is_active
        ORDER BY lower(c.name), c.id
        """;

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<ProductLookupDto?> FindByBarcodeAsync(BarcodeValue code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(code.Value, nameof(code));
        var rows = await _context.Database.ReadAsync(
            BarcodeSql,
            parameters => parameters.AddWithValue("code", NpgsqlDbType.Text, code.Value),
            reader => new ProductLookupDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                EnumCode.Parse<SaleUnit>(reader.GetString(4)),
                reader.GetDecimal(5),
                reader.GetDecimal(6),
                reader.GetBoolean(7),
                reader.GetDecimal(8)),
            ct).ConfigureAwait(false);
        return rows.Count == 0 ? null : rows[0];
    }

    public async Task<IReadOnlyList<ProductSummaryDto>> SearchAsync(
        string normalizedTerm, string rawTerm, bool includeInactive, int limit, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(normalizedTerm);
        ArgumentNullException.ThrowIfNull(rawTerm);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        var raw = rawTerm.Trim();
        return await _context.Database.ReadAsync(
            includeCost ? SearchSqlWithCost : SearchSqlWithoutCost,
            parameters =>
            {
                parameters.AddWithValue("name_pattern", NpgsqlDbType.Text, ProductTextMatch.ContainsPattern(normalizedTerm));
                parameters.AddWithValue("name_prefix", NpgsqlDbType.Text, ProductTextMatch.PrefixPattern(normalizedTerm));
                parameters.AddWithValue("sku_pattern", NpgsqlDbType.Text, ProductTextMatch.ContainsPattern(raw.ToUpperInvariant()));
                parameters.AddWithValue("raw", NpgsqlDbType.Text, raw);
                parameters.AddWithValue("include_inactive", NpgsqlDbType.Boolean, includeInactive);
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
                parameters.AddWithValue("limit", NpgsqlDbType.Integer, limit);
            },
            ProductSummarySql.Read,
            ct).ConfigureAwait(false);
    }

    public async Task<ProductDetailsDto?> GetDetailsAsync(Guid productId, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
    {
        var rows = await _context.Database.ReadAsync(
            includeCost ? DetailsSqlWithCost : DetailsSqlWithoutCost,
            parameters =>
            {
                parameters.AddWithValue("id", NpgsqlDbType.Uuid, productId);
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
            },
            reader => new ProductDetailsDto(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                EnumCode.Parse<SaleUnit>(reader.GetString(5)),
                reader.GetDecimal(6),
                reader.GetDecimal(7),
                reader.IsDBNull(8) ? null : reader.GetDecimal(8),
                reader.GetDecimal(9),
                reader.GetBoolean(10),
                reader.GetDecimal(11),
                reader.GetBoolean(12),
                reader.IsDBNull(13) ? null : reader.GetDecimal(13),
                reader.GetFieldValue<string[]>(14),
                reader.GetFieldValue<DateTimeOffset>(15),
                reader.GetFieldValue<DateTimeOffset>(16)),
            ct).ConfigureAwait(false);
        return rows.Count == 0 ? null : rows[0];
    }

    public async Task<PagedResult<ProductSummaryDto>> ListAsync(ListProductsQuery query, Quantity defaultMinStock, bool includeCost, CancellationToken ct)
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

        switch (query.Status)
        {
            case ProductStatusFilter.Active:
                filter.Add("p.is_active");
                break;
            case ProductStatusFilter.Inactive:
                filter.Add("NOT p.is_active");
                break;
            case ProductStatusFilter.All:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(query), query.Status, "Unknown product status filter.");
        }

        if (query.LowStockOnly)
        {
            filter.Add(ProductSummarySql.LowStockCondition);
        }

        var pageSize = Math.Max(query.PageSize, 1);
        var page = Math.Max(query.Page, 1);
        var sql = $"""
            SELECT {ProductSummarySql.Columns(includeCost)}
            {ProductSummarySql.From}
            {filter.Where}
            ORDER BY {OrderBy(query.SortBy, query.Direction)}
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
            ProductSummarySql.Read,
            ct).ConfigureAwait(false);
        var total = await _context.Database.ScalarAsync<int>(
            countSql,
            parameters =>
            {
                filter.Bind(parameters);
                parameters.AddWithValue("default_min_stock", NpgsqlDbType.Numeric, defaultMinStock.Value);
            },
            ct).ConfigureAwait(false);
        return new PagedResult<ProductSummaryDto>(items, total, page, pageSize);
    }

    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(bool includeInactive, CancellationToken ct)
        => await _context.Database.ReadAsync(
            CategoriesSql,
            parameters => parameters.AddWithValue("include_inactive", NpgsqlDbType.Boolean, includeInactive),
            reader => new CategoryDto(reader.GetGuid(0), reader.GetString(1), reader.GetBoolean(2), reader.GetInt32(3)),
            ct).ConfigureAwait(false);

    private static string SearchSql(bool includeCost) => $"""
        WITH candidates AS (
                SELECT p.id FROM pos.products p WHERE p.search_name LIKE @name_pattern ESCAPE '\'
                UNION
                SELECT p.id FROM pos.products p WHERE p.sku ILIKE @sku_pattern ESCAPE '\'
                UNION
                SELECT b.product_id FROM pos.barcodes b WHERE b.code = @raw)
        SELECT {ProductSummarySql.Columns(includeCost)},
               CASE WHEN EXISTS (SELECT 1 FROM pos.barcodes b WHERE b.code = @raw AND b.product_id = p.id) THEN 0
                    WHEN lower(p.sku) = lower(@raw) THEN 1
                    WHEN p.search_name LIKE @name_prefix ESCAPE '\' THEN 2
                    ELSE 3 END AS rank
        FROM candidates m
        JOIN pos.products p ON p.id = m.id
        LEFT JOIN pos.inventory_items ii ON ii.product_id = p.id
        LEFT JOIN pos.categories c ON c.id = p.category_id
        WHERE @include_inactive OR p.is_active
        ORDER BY rank, p.search_name, p.id
        LIMIT @limit
        """;

    private static string DetailsSql(bool includeCost) => $"""
        SELECT p.id, p.name, p.sku, p.category_id, c.name, p.sale_unit, p.sale_price, p.tax_rate_percent, p.min_stock,
               COALESCE(p.min_stock, @default_min_stock), p.is_active, COALESCE(ii.quantity_on_hand, 0),
               EXISTS (SELECT 1 FROM pos.stock_movements sm WHERE sm.product_id = p.id),
               {(includeCost ? "p.average_cost" : "NULL::numeric")},
               ARRAY(SELECT b.code FROM pos.barcodes b WHERE b.product_id = p.id ORDER BY b.code),
               p.created_at, p.updated_at
        FROM pos.products p
        LEFT JOIN pos.inventory_items ii ON ii.product_id = p.id
        LEFT JOIN pos.categories c ON c.id = p.category_id
        WHERE p.id = @id
        """;

    private static string OrderBy(ProductSortField field, SortDirection direction)
    {
        var dir = direction switch
        {
            SortDirection.Ascending => "ASC",
            SortDirection.Descending => "DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown sort direction."),
        };
        var key = field switch
        {
            ProductSortField.Name => $"p.search_name {dir}",
            ProductSortField.Sku => $"lower(p.sku) {dir} NULLS LAST",
            ProductSortField.SalePrice => $"p.sale_price {dir}",
            ProductSortField.QuantityOnHand => $"COALESCE(ii.quantity_on_hand, 0) {dir}",
            ProductSortField.UpdatedAt => $"p.updated_at {dir}",
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown product sort field."),
        };
        return field == ProductSortField.Name ? $"{key}, p.id {dir}" : $"{key}, p.search_name {dir}, p.id {dir}";
    }
}

/// <summary>
/// The product summary row shared by catalog and inventory reads: product, category name, cached stock, effective
/// minimum (<c>COALESCE(p.min_stock, @default_min_stock)</c>, D11) and, only when allowed, the average cost (P5-2).
/// Requires the <c>@default_min_stock</c> parameter.
/// </summary>
internal static class ProductSummarySql
{
    public const string From = """
        FROM pos.products p
        LEFT JOIN pos.inventory_items ii ON ii.product_id = p.id
        LEFT JOIN pos.categories c ON c.id = p.category_id
        """;

    /// <summary>On hand ≤ effective minimum (negative stock is therefore always low).</summary>
    public const string LowStockCondition = "COALESCE(ii.quantity_on_hand, 0) <= COALESCE(p.min_stock, @default_min_stock)";

    public static string Columns(bool includeCost) =>
        "p.id, p.name, p.sku, p.category_id, c.name, p.sale_unit, p.sale_price, p.tax_rate_percent, p.is_active, "
        + "COALESCE(ii.quantity_on_hand, 0), COALESCE(p.min_stock, @default_min_stock), "
        + (includeCost ? "p.average_cost" : "NULL::numeric");

    public static ProductSummaryDto Read(DbDataReader reader)
    {
        var onHand = reader.GetDecimal(9);
        var effectiveMin = reader.GetDecimal(10);
        return new ProductSummaryDto(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetGuid(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            EnumCode.Parse<SaleUnit>(reader.GetString(5)),
            reader.GetDecimal(6),
            reader.GetDecimal(7),
            reader.GetBoolean(8),
            onHand,
            effectiveMin,
            onHand <= effectiveMin,
            reader.IsDBNull(11) ? null : reader.GetDecimal(11));
    }
}

/// <summary>
/// LIKE patterns for the text search (DATABASE.md §3.1, U1). User text is escaped (<c>\</c>, <c>%</c>, <c>_</c>, used
/// with <c>ESCAPE '\'</c>) and bound as a parameter, never concatenated into SQL.
/// <para>
/// pg_trgm can only extract trigrams from a substring pattern of at least three characters, so a 1–2 character term
/// (<c>'%ab%'</c>) would scan the whole GIN index and recheck every row. For such short terms the match falls back to a
/// PREFIX (<c>'ab%'</c>): pg_trgm extracts the word-start trigrams (<c>"  a"</c>, <c>" ab"</c>) from an anchored pattern,
/// so the index still narrows the candidates, and "names starting with" is the useful answer for one or two letters.
/// </para>
/// </summary>
internal static class ProductTextMatch
{
    public const int TrigramMinLength = 3;

    /// <summary><c>%term%</c>, or <c>term%</c> for terms shorter than <see cref="TrigramMinLength"/>.</summary>
    public static string ContainsPattern(string term)
    {
        var escaped = EscapeLike(term);
        return term.Length >= TrigramMinLength ? "%" + escaped + "%" : escaped + "%";
    }

    public static string PrefixPattern(string term) => EscapeLike(term) + "%";

    /// <summary>Normalized term as a substring (or prefix) of <c>search_name</c>, or case-insensitively of the SKU.</summary>
    public static void AddNameOrSku(SqlFilter filter, string normalizedTerm)
    {
        var pattern = ContainsPattern(normalizedTerm);
        filter.Add(
            @"(p.search_name LIKE @name_pattern ESCAPE '\' OR p.sku ILIKE @name_pattern ESCAPE '\')",
            parameters => parameters.AddWithValue("name_pattern", NpgsqlDbType.Text, pattern));
    }

    public static string EscapeLike(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length + 4);
        foreach (var c in text)
        {
            if (c is '\\' or '%' or '_')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}

/// <summary>A WHERE clause assembled from constant SQL fragments plus the binders of their parameters.</summary>
internal sealed class SqlFilter
{
    private readonly List<string> _conditions = [];
    private readonly List<Action<NpgsqlParameterCollection>> _binders = [];

    public string Where => _conditions.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", _conditions);

    public void Add(string condition, Action<NpgsqlParameterCollection>? bind = null)
    {
        _conditions.Add(condition);
        if (bind is not null)
        {
            _binders.Add(bind);
        }
    }

    public void Bind(NpgsqlParameterCollection parameters)
    {
        foreach (var bind in _binders)
        {
            bind(parameters);
        }
    }
}
