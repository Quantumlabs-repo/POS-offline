using YourPOS.Domain.Common;

namespace YourPOS.Domain.Returns;

/// <summary>
/// An immutable return of items from one original sale (DATABASE §3.6 <c>returns</c>, ARCHITECTURE §3.6). The original
/// sale is never changed. <see cref="RefundTotal"/> and <see cref="TaxTotal"/> are the sums of the lines.
/// </summary>
public sealed class Return
{
    public const int ReasonMaxLength = 500;

    private readonly List<ReturnItem> _items = [];

    private Return()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Gapless number from the <c>RETURN</c> document counter (U2).</summary>
    public long Number { get; private set; }

    public Guid SaleId { get; private set; }

    public Guid CashSessionId { get; private set; }

    public Guid ProcessedByUserId { get; private set; }

    public DateTimeOffset ReturnedAt { get; private set; }

    public DateOnly BusinessDate { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public RefundMethod RefundMethod { get; private set; }

    public Money RefundTotal { get; private set; }

    public Money TaxTotal { get; private set; }

    public IReadOnlyList<ReturnItem> Items => _items;

    /// <summary>
    /// Records a return: reason 1–500 characters (trimmed); at least one line numbered 1..n with a positive quantity
    /// and non-negative refund and tax amounts. Returnable quantities and refund amounts are computed and checked by
    /// the return policy and handler under the sale's advisory lock.
    /// </summary>
    /// <param name="number">The allocated return number.</param>
    /// <param name="saleId">The original sale.</param>
    /// <param name="cashSessionId">The open cash session.</param>
    /// <param name="processedByUserId">The processing user.</param>
    /// <param name="reason">Why the goods came back.</param>
    /// <param name="refundMethod">Cash or card.</param>
    /// <param name="lines">Returned lines in entry order.</param>
    /// <param name="businessDate">Store-local date of <paramref name="now"/>.</param>
    /// <param name="now">Return instant (UTC).</param>
    public static DomainResult<Return> Create(
        long number,
        Guid saleId,
        Guid cashSessionId,
        Guid processedByUserId,
        string? reason,
        RefundMethod refundMethod,
        IReadOnlyList<ReturnLineSpec> lines,
        DateOnly businessDate,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var trimmedReason = TextRules.NullIfBlank(reason);
        if (trimmedReason is null)
        {
            return DomainResult<Return>.Failure(ReturnsErrors.ReasonRequired);
        }

        if (trimmedReason.Length > ReasonMaxLength)
        {
            return DomainResult<Return>.Failure(ReturnsErrors.ReasonTooLong);
        }

        if (lines.Count == 0)
        {
            return DomainResult<Return>.Failure(ReturnsErrors.NoLines);
        }

        var result = new Return
        {
            Id = Guid.CreateVersion7(),
            Number = Ensure.Positive(number),
            SaleId = Ensure.NotEmpty(saleId),
            CashSessionId = Ensure.NotEmpty(cashSessionId),
            ProcessedByUserId = Ensure.NotEmpty(processedByUserId),
            ReturnedAt = Ensure.Utc(now),
            BusinessDate = businessDate,
            Reason = trimmedReason,
            RefundMethod = Ensure.Defined(refundMethod),
        };

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Lines must not contain null.", nameof(lines));
            Ensure.NotEmpty(line.SaleItemId, nameof(line.SaleItemId));
            Ensure.NotEmpty(line.ProductId, nameof(line.ProductId));
            var error = Validate(line, index + 1);
            if (error is not null)
            {
                return DomainResult<Return>.Failure(error);
            }

            result._items.Add(new ReturnItem(result.Id, line));
        }

        result.RefundTotal = Money.Sum(result._items.Select(item => item.RefundAmount));
        result.TaxTotal = Money.Sum(result._items.Select(item => item.TaxAmount));
        return DomainResult<Return>.Success(result);
    }

    private static DomainError? Validate(ReturnLineSpec line, int expectedLineNumber)
    {
        if (line.LineNumber != expectedLineNumber || line.LineNumber > short.MaxValue)
        {
            return LineError(ReturnsErrors.InvalidLineNumbering, expectedLineNumber);
        }

        if (!line.Quantity.IsPositive)
        {
            return LineError(ReturnsErrors.QuantityNotPositive, expectedLineNumber);
        }

        return line.RefundAmount.IsNegative || line.TaxAmount.IsNegative
            ? LineError(ReturnsErrors.NegativeAmount, expectedLineNumber)
            : null;
    }

    private static DomainError LineError(string code, int lineNumber)
        => DomainError.Create(code, new Dictionary<string, object> { ["lineNumber"] = lineNumber });
}
