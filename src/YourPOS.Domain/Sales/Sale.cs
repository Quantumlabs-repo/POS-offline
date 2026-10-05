using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Sales;

/// <summary>
/// A completed, immutable sale (DATABASE §3.4 <c>sales</c>, ARCHITECTURE §3.4). It exists only in completed form,
/// created by <see cref="Complete"/>; corrections go through returns. Document totals are the sums of the lines.
/// </summary>
public sealed class Sale
{
    private readonly List<SaleItem> _items = [];
    private readonly List<Payment> _payments = [];

    private Sale()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Gapless number from the <c>SALE</c> document counter (U2).</summary>
    public long Number { get; private set; }

    public Guid CashSessionId { get; private set; }

    public Guid CashierUserId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public DateTimeOffset CompletedAt { get; private set; }

    /// <summary>Store-local date of <see cref="CompletedAt"/>, derived by the caller at write time.</summary>
    public DateOnly BusinessDate { get; private set; }

    /// <summary>Snapshot of the tax mode at sale time.</summary>
    public bool PricesIncludeTax { get; private set; }

    public Money Subtotal { get; private set; }

    public Money DiscountTotal { get; private set; }

    public Money TaxTotal { get; private set; }

    /// <summary>Amount due: subtotal − discounts (+ tax when prices exclude tax).</summary>
    public Money Total { get; private set; }

    public IReadOnlyList<SaleItem> Items => _items;

    public IReadOnlyList<Payment> Payments => _payments;

    /// <summary>
    /// Builds the completed sale from pre-priced lines and payments and validates the DATABASE §3.4 invariants:
    /// at least one line numbered 1..n; positive quantities (integral for <c>EACH</c>); non-negative amounts; line
    /// discount ≤ line subtotal; line total = subtotal − discount (+ tax when prices exclude tax); payments sum exactly
    /// to the total, each positive, at most one cash payment, tendered amount (cash only) ≥ applied amount, reference
    /// (card only) ≤ 20 characters, and no payments for a zero total. Totals are computed here as sums of the lines.
    /// </summary>
    /// <param name="saleId">The cart's client-generated UUIDv7 (<c>checkout_drafts.cart_id</c>), which becomes the sale id.</param>
    /// <param name="number">The allocated sale number.</param>
    /// <param name="cashSessionId">The open cash session.</param>
    /// <param name="cashierUserId">The cashier.</param>
    /// <param name="customerId">The optional customer.</param>
    /// <param name="pricesIncludeTax">The tax mode snapshot.</param>
    /// <param name="lines">Priced lines in cart order.</param>
    /// <param name="payments">Tenders.</param>
    /// <param name="businessDate">Store-local date of <paramref name="now"/>.</param>
    /// <param name="now">Completion instant (UTC).</param>
    public static DomainResult<Sale> Complete(
        Guid saleId,
        long number,
        Guid cashSessionId,
        Guid cashierUserId,
        Guid? customerId,
        bool pricesIncludeTax,
        IReadOnlyList<SaleLineSpec> lines,
        IReadOnlyList<PaymentSpec> payments,
        DateOnly businessDate,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(payments);
        var sale = new Sale
        {
            Id = Ensure.NotEmpty(saleId),
            Number = Ensure.Positive(number),
            CashSessionId = Ensure.NotEmpty(cashSessionId),
            CashierUserId = Ensure.NotEmpty(cashierUserId),
            CustomerId = Ensure.NotEmpty(customerId),
            CompletedAt = Ensure.Utc(now),
            BusinessDate = businessDate,
            PricesIncludeTax = pricesIncludeTax,
        };

        var linesResult = sale.AddLines(lines);
        if (linesResult.IsFailure)
        {
            return DomainResult<Sale>.Failure(linesResult.Error);
        }

        var paymentsResult = sale.AddPayments(payments);
        return paymentsResult.IsFailure
            ? DomainResult<Sale>.Failure(paymentsResult.Error)
            : DomainResult<Sale>.Success(sale);
    }

    private DomainResult AddLines(IReadOnlyList<SaleLineSpec> lines)
    {
        if (lines.Count == 0)
        {
            return DomainResult.Failure(SalesErrors.NoLines);
        }

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index] ?? throw new ArgumentException("Lines must not contain null.", nameof(lines));
            var error = Validate(line, index + 1);
            if (error is not null)
            {
                return DomainResult.Failure(error);
            }

            _items.Add(new SaleItem(Id, line, Ensure.Text(line.ProductName, 1, Product.NameMaxLength, nameof(lines))));
        }

        Subtotal = Money.Sum(_items.Select(item => item.LineSubtotal));
        DiscountTotal = Money.Sum(_items.Select(item => item.DiscountAmount));
        TaxTotal = Money.Sum(_items.Select(item => item.TaxAmount));
        Total = PricesIncludeTax ? Subtotal - DiscountTotal : Subtotal - DiscountTotal + TaxTotal;
        return DomainResult.Success();
    }

    private DomainError? Validate(SaleLineSpec line, int expectedLineNumber)
    {
        Ensure.NotEmpty(line.ProductId, nameof(line.ProductId));
        Ensure.Defined(line.SaleUnit, nameof(line.SaleUnit));
        if (line.LineNumber != expectedLineNumber || line.LineNumber > short.MaxValue)
        {
            return LineError(SalesErrors.InvalidLineNumbering, expectedLineNumber);
        }

        if (!line.Quantity.IsPositive)
        {
            return LineError(SalesErrors.QuantityNotPositive, expectedLineNumber);
        }

        if (line.SaleUnit == SaleUnit.Each && !line.Quantity.IsIntegral)
        {
            return LineError(SalesErrors.QuantityNotIntegral, expectedLineNumber);
        }

        Money[] amounts = [line.UnitPrice, line.LineSubtotal, line.DiscountAmount, line.TaxAmount, line.LineTotal, line.UnitCost];
        if (amounts.Any(amount => amount.IsNegative))
        {
            return LineError(SalesErrors.NegativeAmount, expectedLineNumber);
        }

        if (line.DiscountAmount > line.LineSubtotal)
        {
            return LineError(SalesErrors.DiscountExceedsSubtotal, expectedLineNumber);
        }

        var expectedTotal = PricesIncludeTax
            ? line.LineSubtotal - line.DiscountAmount
            : line.LineSubtotal - line.DiscountAmount + line.TaxAmount;
        return line.LineTotal != expectedTotal ? LineError(SalesErrors.LineTotalMismatch, expectedLineNumber) : null;
    }

    private DomainResult AddPayments(IReadOnlyList<PaymentSpec> payments)
    {
        if (Total.IsZero && payments.Count > 0)
        {
            return DomainResult.Failure(SalesErrors.PaymentsNotAllowedForZeroTotal);
        }

        var cashPayments = 0;
        foreach (var spec in payments)
        {
            ArgumentNullException.ThrowIfNull(spec, nameof(payments));
            Ensure.Defined(spec.Method, nameof(spec.Method));
            if (!spec.Amount.IsPositive)
            {
                return DomainResult.Failure(SalesErrors.PaymentAmountNotPositive);
            }

            if (spec.TenderedAmount is { } tendered)
            {
                if (spec.Method != PaymentMethod.Cash)
                {
                    return DomainResult.Failure(SalesErrors.TenderedNotAllowed);
                }

                if (tendered < spec.Amount)
                {
                    return DomainResult.Failure(SalesErrors.TenderedLessThanAmount);
                }
            }

            var reference = TextRules.NullIfBlank(spec.Reference);
            if (reference is not null && spec.Method != PaymentMethod.Card)
            {
                return DomainResult.Failure(SalesErrors.ReferenceNotAllowed);
            }

            if (reference is { Length: > Payment.ReferenceMaxLength })
            {
                return DomainResult.Failure(SalesErrors.ReferenceTooLong);
            }

            if (spec.Method == PaymentMethod.Cash && ++cashPayments > 1)
            {
                return DomainResult.Failure(SalesErrors.MultipleCashPayments);
            }

            _payments.Add(new Payment(Id, spec.Method, spec.Amount, spec.TenderedAmount, reference));
        }

        return Money.Sum(_payments.Select(payment => payment.Amount)) == Total
            ? DomainResult.Success()
            : DomainResult.Failure(SalesErrors.PaymentTotalMismatch);
    }

    private static DomainError LineError(string code, int lineNumber)
        => DomainError.Create(code, new Dictionary<string, object> { ["lineNumber"] = lineNumber });
}
