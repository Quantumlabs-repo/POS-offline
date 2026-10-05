using YourPOS.Domain.Common;

namespace YourPOS.Domain.Purchasing;

/// <summary>
/// A received, immutable purchase (DATABASE §3.5 <c>purchases</c>, ARCHITECTURE §3.5), recorded at receipt by
/// <see cref="Receive"/>. <see cref="TotalCost"/> is the sum of the line totals.
/// </summary>
public sealed class Purchase
{
    public const int InvoiceReferenceMaxLength = 64;
    public const int NotesMaxLength = 2000;

    private readonly List<PurchaseItem> _items = [];

    private Purchase()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Gapless number from the <c>PURCHASE</c> document counter (U2).</summary>
    public long Number { get; private set; }

    public Guid SupplierId { get; private set; }

    public string? SupplierInvoiceRef { get; private set; }

    public DateOnly? InvoiceDate { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public Guid ReceivedByUserId { get; private set; }

    public Money TotalCost { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyList<PurchaseItem> Items => _items;

    /// <summary>
    /// Records a received purchase: at least one line numbered 1..n, each with a positive quantity and non-negative
    /// unit cost and line total; optional invoice reference ≤ 64 and notes ≤ 2000 characters (blank becomes null).
    /// Supplier activity and invoice-reference uniqueness are handler/database rules.
    /// </summary>
    /// <param name="number">The allocated purchase number.</param>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="supplierInvoiceRef">The supplier's invoice number, if any.</param>
    /// <param name="invoiceDate">The date printed on the supplier invoice, if any.</param>
    /// <param name="lines">Received lines in entry order.</param>
    /// <param name="receivedByUserId">The receiving user.</param>
    /// <param name="notes">Optional notes.</param>
    /// <param name="businessDate">Store-local date of <paramref name="now"/>.</param>
    /// <param name="now">Receipt instant (UTC).</param>
    public static DomainResult<Purchase> Receive(
        long number,
        Guid supplierId,
        string? supplierInvoiceRef,
        DateOnly? invoiceDate,
        IReadOnlyList<PurchaseLineSpec> lines,
        Guid receivedByUserId,
        string? notes,
        DateOnly businessDate,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var invoiceRef = TextRules.NullIfBlank(supplierInvoiceRef);
        if (invoiceRef is { Length: > InvoiceReferenceMaxLength })
        {
            return DomainResult<Purchase>.Failure(PurchasingErrors.InvoiceReferenceTooLong);
        }

        var trimmedNotes = TextRules.NullIfBlank(notes);
        if (trimmedNotes is { Length: > NotesMaxLength })
        {
            return DomainResult<Purchase>.Failure(PurchasingErrors.NotesTooLong);
        }

        if (lines.Count == 0)
        {
            return DomainResult<Purchase>.Failure(PurchasingErrors.NoLines);
        }

        var purchase = new Purchase
        {
            Id = Guid.CreateVersion7(),
            Number = Ensure.Positive(number),
            SupplierId = Ensure.NotEmpty(supplierId),
            SupplierInvoiceRef = invoiceRef,
            InvoiceDate = invoiceDate,
            ReceivedAt = Ensure.Utc(now),
            BusinessDate = businessDate,
            ReceivedByUserId = Ensure.NotEmpty(receivedByUserId),
            Notes = trimmedNotes,
        };

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Lines must not contain null.", nameof(lines));
            Ensure.NotEmpty(line.ProductId, nameof(line.ProductId));
            var error = Validate(line, index + 1);
            if (error is not null)
            {
                return DomainResult<Purchase>.Failure(error);
            }

            purchase._items.Add(new PurchaseItem(purchase.Id, line));
        }

        purchase.TotalCost = Money.Sum(purchase._items.Select(item => item.LineTotal));
        return DomainResult<Purchase>.Success(purchase);
    }

    private static DomainError? Validate(PurchaseLineSpec line, int expectedLineNumber)
    {
        if (line.LineNumber != expectedLineNumber || line.LineNumber > short.MaxValue)
        {
            return LineError(PurchasingErrors.InvalidLineNumbering, expectedLineNumber);
        }

        if (!line.Quantity.IsPositive)
        {
            return LineError(PurchasingErrors.QuantityNotPositive, expectedLineNumber);
        }

        return line.UnitCost.IsNegative || line.LineTotal.IsNegative
            ? LineError(PurchasingErrors.NegativeAmount, expectedLineNumber)
            : null;
    }

    private static DomainError LineError(string code, int lineNumber)
        => DomainError.Create(code, new Dictionary<string, object> { ["lineNumber"] = lineNumber });
}
