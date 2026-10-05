using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;

namespace YourPOS.Infrastructure.Persistence.Health;

/// <summary>Read-only deep integrity queries of DATABASE.md §6, §7.4 and §14. Reports; never repairs.</summary>
public sealed class DatabaseIntegrityCheck(PosDbContext context) : IDatabaseIntegrityCheck
{
    /// <summary>
    /// Per counter: documents used, numbers retired by restores (U2-R), documents inside a retired range and overlapping
    /// retired ranges (each number must be explained exactly once).
    /// </summary>
    internal const string DocumentNumbersSql = """
        WITH docs AS (
                SELECT 'SALE'::text AS document_type, sale_number AS number FROM pos.sales
                UNION ALL SELECT 'RETURN', return_number FROM pos.returns
                UNION ALL SELECT 'PURCHASE', purchase_number FROM pos.purchases),
             used AS (
                SELECT document_type, count(*) AS n, max(number) AS max_number FROM docs GROUP BY document_type),
             retired AS (
                SELECT document_type, sum(last_number - first_number + 1) AS n, max(last_number) AS max_number
                FROM pos.document_number_retirements GROUP BY document_type),
             in_retired AS (
                SELECT d.document_type, count(*) AS n
                FROM docs d JOIN pos.document_number_retirements r
                  ON r.document_type = d.document_type AND d.number BETWEEN r.first_number AND r.last_number
                GROUP BY d.document_type),
             overlapping AS (
                SELECT a.document_type, count(*) AS n
                FROM pos.document_number_retirements a JOIN pos.document_number_retirements b
                  ON a.document_type = b.document_type AND a.id < b.id
                 AND a.first_number <= b.last_number AND b.first_number <= a.last_number
                GROUP BY a.document_type)
        SELECT c.document_type, c.next_number,
               COALESCE(u.n, 0), COALESCE(u.max_number, 0),
               COALESCE(r.n, 0)::bigint, COALESCE(r.max_number, 0),
               COALESCE(i.n, 0), COALESCE(o.n, 0)
        FROM pos.document_counters c
        LEFT JOIN used u ON u.document_type = c.document_type
        LEFT JOIN retired r ON r.document_type = c.document_type
        LEFT JOIN in_retired i ON i.document_type = c.document_type
        LEFT JOIN overlapping o ON o.document_type = c.document_type
        ORDER BY c.document_type
        """;

    /// <summary>Cache vs ledger sum, and cache vs the latest movement's running balance (by seq, R13).</summary>
    internal const string InventorySql = """
        WITH ledger AS (
                SELECT product_id, SUM(quantity_change) AS qty FROM pos.stock_movements GROUP BY product_id),
             latest AS (
                SELECT DISTINCT ON (product_id) product_id, quantity_after
                FROM pos.stock_movements ORDER BY product_id, seq DESC)
        SELECT ii.product_id, ii.quantity_on_hand, COALESCE(l.qty, 0), la.quantity_after
        FROM pos.inventory_items ii
        LEFT JOIN ledger l ON l.product_id = ii.product_id
        LEFT JOIN latest la ON la.product_id = ii.product_id
        WHERE ii.quantity_on_hand <> COALESCE(l.qty, 0)
           OR (la.quantity_after IS NOT NULL AND la.quantity_after <> ii.quantity_on_hand)
        ORDER BY ii.product_id
        """;

    internal const string PaymentBalanceSql = """
        SELECT s.id, s.sale_number, s.total, COALESCE(SUM(p.amount), 0)
        FROM pos.sales s
        LEFT JOIN pos.payments p ON p.sale_id = s.id
        GROUP BY s.id, s.sale_number, s.total
        HAVING s.total <> COALESCE(SUM(p.amount), 0)
        ORDER BY s.sale_number
        """;

    internal const string OverReturnSql = """
        SELECT si.id, si.sale_id, si.quantity, SUM(ri.quantity)
        FROM pos.sale_items si
        JOIN pos.return_items ri ON ri.sale_item_id = si.id
        GROUP BY si.id, si.sale_id, si.quantity
        HAVING SUM(ri.quantity) > si.quantity
        ORDER BY si.sale_id, si.id
        """;

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<IReadOnlyList<DocumentNumberReconciliation>> ReconcileDocumentNumbersAsync(CancellationToken ct)
        => await _context.Database.ReadAsync(DocumentNumbersSql, null, reader => new DocumentNumberReconciliation(
            EnumCode.Parse<DocumentKind>(reader.GetString(0)),
            reader.GetInt64(1),
            reader.GetInt64(2),
            reader.GetInt64(3),
            reader.GetInt64(4),
            reader.GetInt64(5),
            reader.GetInt64(6),
            reader.GetInt64(7)), ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<InventoryDiscrepancy>> FindInventoryDiscrepanciesAsync(CancellationToken ct)
        => await _context.Database.ReadAsync(InventorySql, null, reader => new InventoryDiscrepancy(
            reader.GetGuid(0),
            reader.GetDecimal(1),
            reader.GetDecimal(2),
            reader.IsDBNull(3) ? null : reader.GetDecimal(3)), ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PaymentBalanceDiscrepancy>> FindPaymentBalanceDiscrepanciesAsync(CancellationToken ct)
        => await _context.Database.ReadAsync(PaymentBalanceSql, null, reader => new PaymentBalanceDiscrepancy(
            reader.GetGuid(0),
            reader.GetInt64(1),
            reader.GetDecimal(2),
            reader.GetDecimal(3)), ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<OverReturnDiscrepancy>> FindOverReturnsAsync(CancellationToken ct)
        => await _context.Database.ReadAsync(OverReturnSql, null, reader => new OverReturnDiscrepancy(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetDecimal(2),
            reader.GetDecimal(3)), ct).ConfigureAwait(false);

    public async Task<DatabaseIntegrityReport> RunAsync(CancellationToken ct)
        => new(
            await ReconcileDocumentNumbersAsync(ct).ConfigureAwait(false),
            await FindInventoryDiscrepanciesAsync(ct).ConfigureAwait(false),
            await FindPaymentBalanceDiscrepanciesAsync(ct).ConfigureAwait(false),
            await FindOverReturnsAsync(ct).ConfigureAwait(false));
}
