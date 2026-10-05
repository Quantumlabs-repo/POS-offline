using YourPOS.Domain.Documents;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The read-only deep integrity checks of DATABASE.md §14 (run by <c>RunIntegrityCheckCommand</c>, the "Verify
/// inventory" action and the integration tests after every scenario). Every check only reports; nothing is ever
/// "fixed" here (repair is the audited <c>RebuildInventoryCacheCommand</c>, §7.4).
/// </summary>
public interface IDatabaseIntegrityCheck
{
    /// <summary>
    /// Document-number reconciliation (DATABASE.md §6, U2/U2-R), one row per counter: every number in
    /// <c>1 … next_number − 1</c> must be used by exactly one document or lie in exactly one restore-retired range.
    /// </summary>
    Task<IReadOnlyList<DocumentNumberReconciliation>> ReconcileDocumentNumbersAsync(CancellationToken ct);

    /// <summary>
    /// Inventory cache vs ledger (DATABASE.md §7.4): products whose <c>quantity_on_hand</c> differs from Σ
    /// <c>quantity_change</c>, or from the <c>quantity_after</c> of their latest movement (by <c>seq</c>).
    /// </summary>
    Task<IReadOnlyList<InventoryDiscrepancy>> FindInventoryDiscrepanciesAsync(CancellationToken ct);

    /// <summary>Sales whose Σ <c>payments.amount</c> differs from <c>sales.total</c> (DATABASE.md §3.4, §14).</summary>
    Task<IReadOnlyList<PaymentBalanceDiscrepancy>> FindPaymentBalanceDiscrepanciesAsync(CancellationToken ct);

    /// <summary>Sale lines whose returned quantity exceeds the sold quantity (DATABASE.md §3.6, §14).</summary>
    Task<IReadOnlyList<OverReturnDiscrepancy>> FindOverReturnsAsync(CancellationToken ct);

    /// <summary>All of the above.</summary>
    Task<DatabaseIntegrityReport> RunAsync(CancellationToken ct);
}

/// <summary>Reconciliation figures of one document counter.</summary>
/// <param name="Kind">The counter.</param>
/// <param name="NextNumber">The number the next document will get.</param>
/// <param name="DocumentCount">Documents of this kind.</param>
/// <param name="MaxDocumentNumber">Highest document number (0 when none).</param>
/// <param name="RetiredCount">Numbers covered by restore-retired ranges.</param>
/// <param name="MaxRetiredNumber">Highest retired number (0 when none).</param>
/// <param name="DocumentsInRetiredRanges">Documents whose number lies inside a retired range (must be 0).</param>
/// <param name="OverlappingRetiredRanges">Pairs of retired ranges that overlap (must be 0).</param>
public sealed record DocumentNumberReconciliation(
    DocumentKind Kind,
    long NextNumber,
    long DocumentCount,
    long MaxDocumentNumber,
    long RetiredCount,
    long MaxRetiredNumber,
    long DocumentsInRetiredRanges,
    long OverlappingRetiredRanges)
{
    /// <summary>
    /// <c>documents + retired = next_number − 1</c>, the counter is not behind the highest used or retired number, and
    /// no number is double-explained. Together with the unique number constraints this proves there is no unexplained gap.
    /// </summary>
    public bool IsConsistent =>
        NextNumber - 1 == DocumentCount + RetiredCount
        && NextNumber - 1 >= Math.Max(MaxDocumentNumber, MaxRetiredNumber)
        && DocumentsInRetiredRanges == 0
        && OverlappingRetiredRanges == 0;
}

/// <summary>A product whose cached stock disagrees with its ledger.</summary>
/// <param name="ProductId">The product.</param>
/// <param name="QuantityOnHand">The cached quantity (<c>inventory_items.quantity_on_hand</c>).</param>
/// <param name="LedgerQuantity">Σ <c>stock_movements.quantity_change</c>.</param>
/// <param name="LatestQuantityAfter"><c>quantity_after</c> of the latest movement by <c>seq</c>; null without movements.</param>
public sealed record InventoryDiscrepancy(Guid ProductId, decimal QuantityOnHand, decimal LedgerQuantity, decimal? LatestQuantityAfter);

public sealed record PaymentBalanceDiscrepancy(Guid SaleId, long SaleNumber, decimal Total, decimal PaymentsTotal);

public sealed record OverReturnDiscrepancy(Guid SaleItemId, Guid SaleId, decimal SoldQuantity, decimal ReturnedQuantity);

public sealed record DatabaseIntegrityReport(
    IReadOnlyList<DocumentNumberReconciliation> DocumentNumbers,
    IReadOnlyList<InventoryDiscrepancy> Inventory,
    IReadOnlyList<PaymentBalanceDiscrepancy> PaymentBalances,
    IReadOnlyList<OverReturnDiscrepancy> OverReturns)
{
    public bool IsClean =>
        DocumentNumbers.All(row => row.IsConsistent) && Inventory.Count == 0 && PaymentBalances.Count == 0 && OverReturns.Count == 0;
}
