using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Sales;

namespace YourPOS.Domain.Tests.Sales;

public sealed class SaleCompleteTests
{
    private static readonly Guid SessionId = Guid.CreateVersion7();

    [Fact]
    public void Complete_TaxExclusive_ComputesTotalsAsSumsOfLines()
    {
        var cartId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();
        SaleLineSpec[] lines =
        [
            Line(1, qty: 2m, unitPrice: 5m, subtotal: 10m, discount: 1m, tax: 0.99m, total: 9.99m),
            Line(2, qty: 1m, unitPrice: 3m, subtotal: 3m, discount: 0m, tax: 0.33m, total: 3.33m),
        ];

        var sale = Sale.Complete(cartId, 17, SessionId, TestData.UserId, customerId, false, lines,
            [new PaymentSpec(PaymentMethod.Cash, new Money(13.32m), new Money(20m))], TestData.Today, TestData.Now).Value;

        sale.Id.ShouldBe(cartId);
        sale.Number.ShouldBe(17);
        sale.CustomerId.ShouldBe(customerId);
        sale.CompletedAt.ShouldBe(TestData.Now);
        sale.BusinessDate.ShouldBe(TestData.Today);
        sale.Subtotal.ShouldBe(new Money(13m));
        sale.DiscountTotal.ShouldBe(new Money(1m));
        sale.TaxTotal.ShouldBe(new Money(1.32m));
        sale.Total.ShouldBe(new Money(13.32m));
        sale.Items.Select(i => (int)i.LineNumber).ShouldBe([1, 2]);
        sale.Items.ShouldAllBe(i => i.SaleId == cartId);
        sale.Items[0].UnitCost.ShouldBe(new Money(1.2345m));
        sale.Items[0].ProductName.ShouldBe("Item 1");
        sale.Payments.Single().ChangeGiven().ShouldBe(new Money(6.68m));
        sale.Payments.Single().SaleId.ShouldBe(cartId);
    }

    [Fact]
    public void Complete_TaxInclusive_TotalExcludesExtractedTax()
    {
        var sale = Complete(true, [Line(1, 1m, 11m, 11m, 0m, tax: 1m, total: 11m)], [Cash(11m)]).Value;
        sale.TaxTotal.ShouldBe(new Money(1m));
        sale.Total.ShouldBe(new Money(11m));
    }

    [Fact]
    public void Complete_NoLines_ReturnsNoLines()
        => Complete(false, [], []).Error!.Code.ShouldBe(SalesErrors.NoLines);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Complete_LineNumbersNotSequential_ReturnsInvalidLineNumbering(int firstLineNumber)
        => Complete(false, [Line(firstLineNumber, 1m, 1m, 1m, 0m, 0m, 1m)], [Cash(1m)]).Error!.Code.ShouldBe(SalesErrors.InvalidLineNumbering);

    [Fact]
    public void Complete_DuplicateLineNumber_ReturnsInvalidLineNumbering()
    {
        var error = Complete(false, [Line(1, 1m, 1m, 1m, 0m, 0m, 1m), Line(1, 1m, 1m, 1m, 0m, 0m, 1m)], [Cash(2m)]).Error!;
        error.Code.ShouldBe(SalesErrors.InvalidLineNumbering);
        error.Args!["lineNumber"].ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Complete_NonPositiveQuantity_ReturnsQuantityNotPositive(decimal qty)
        => Complete(false, [Line(1, qty, 1m, 0m, 0m, 0m, 0m)], []).Error!.Code.ShouldBe(SalesErrors.QuantityNotPositive);

    [Fact]
    public void Complete_FractionalEach_ReturnsQuantityNotIntegral()
        => Complete(false, [Line(1, 1.5m, 2m, 3m, 0m, 0m, 3m)], [Cash(3m)]).Error!.Code.ShouldBe(SalesErrors.QuantityNotIntegral);

    [Fact]
    public void Complete_FractionalKg_Allowed()
        => Complete(false, [Line(1, 1.5m, 2m, 3m, 0m, 0m, 3m, SaleUnit.Kg)], [Cash(3m)]).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Complete_NegativeAmount_ReturnsNegativeAmount()
        => Complete(false, [Line(1, 1m, 1m, 1m, 0m, -0.1m, 0.9m)], [Cash(0.9m)]).Error!.Code.ShouldBe(SalesErrors.NegativeAmount);

    [Fact]
    public void Complete_DiscountAboveSubtotal_ReturnsDiscountExceedsSubtotal()
        => Complete(false, [Line(1, 1m, 1m, 1m, 1.01m, 0m, 0m)], []).Error!.Code.ShouldBe(SalesErrors.DiscountExceedsSubtotal);

    [Theory]
    [InlineData(false, 9.98)]
    [InlineData(true, 9.99)]
    public void Complete_LineTotalNotMatchingFormula_ReturnsLineTotalMismatch(bool pricesIncludeTax, decimal total)
        => Complete(pricesIncludeTax, [Line(1, 1m, 10m, 10m, 1m, 0.99m, total)], [Cash(total)]).Error!.Code.ShouldBe(SalesErrors.LineTotalMismatch);

    [Fact]
    public void Complete_PaymentsNotSummingToTotal_ReturnsPaymentTotalMismatch()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [Cash(9.99m)]).Error!.Code.ShouldBe(SalesErrors.PaymentTotalMismatch);

    [Fact]
    public void Complete_PositiveTotalWithoutPayments_ReturnsPaymentTotalMismatch()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], []).Error!.Code.ShouldBe(SalesErrors.PaymentTotalMismatch);

    [Fact]
    public void Complete_SplitTender_Allowed()
    {
        var sale = Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)],
            [new PaymentSpec(PaymentMethod.Card, new Money(6m), Reference: " A1B2 "), Cash(4m)]).Value;
        sale.Payments.Count.ShouldBe(2);
        sale.Payments[0].Reference.ShouldBe("A1B2");
        sale.Payments[0].ChangeGiven().ShouldBe(Money.Zero);
    }

    [Fact]
    public void Complete_ZeroTotalWithoutPayments_Allowed()
    {
        var sale = Complete(false, [Line(1, 1m, 10m, 10m, 10m, 0m, 0m)], []).Value;
        sale.Total.ShouldBe(Money.Zero);
        sale.Payments.ShouldBeEmpty();
    }

    [Fact]
    public void Complete_ZeroTotalWithPayment_ReturnsPaymentsNotAllowed()
        => Complete(false, [Line(1, 1m, 10m, 10m, 10m, 0m, 0m)], [Cash(1m)]).Error!.Code.ShouldBe(SalesErrors.PaymentsNotAllowedForZeroTotal);

    [Fact]
    public void Complete_TwoCashPayments_ReturnsMultipleCashPayments()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [Cash(5m), Cash(5m)]).Error!.Code.ShouldBe(SalesErrors.MultipleCashPayments);

    [Fact]
    public void Complete_ZeroPaymentAmount_ReturnsPaymentAmountNotPositive()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [Cash(10m), new PaymentSpec(PaymentMethod.Card, Money.Zero)])
            .Error!.Code.ShouldBe(SalesErrors.PaymentAmountNotPositive);

    [Fact]
    public void Complete_TenderedOnCard_ReturnsTenderedNotAllowed()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [new PaymentSpec(PaymentMethod.Card, new Money(10m), new Money(10m))])
            .Error!.Code.ShouldBe(SalesErrors.TenderedNotAllowed);

    [Fact]
    public void Complete_TenderedBelowAmount_ReturnsTenderedLessThanAmount()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [new PaymentSpec(PaymentMethod.Cash, new Money(10m), new Money(9m))])
            .Error!.Code.ShouldBe(SalesErrors.TenderedLessThanAmount);

    [Fact]
    public void Complete_ReferenceOnCash_ReturnsReferenceNotAllowed()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [new PaymentSpec(PaymentMethod.Cash, new Money(10m), Reference: "X")])
            .Error!.Code.ShouldBe(SalesErrors.ReferenceNotAllowed);

    [Fact]
    public void Complete_ReferenceTooLong_ReturnsReferenceTooLong()
        => Complete(false, [Line(1, 1m, 10m, 10m, 0m, 0m, 10m)], [new PaymentSpec(PaymentMethod.Card, new Money(10m), Reference: new string('9', 21))])
            .Error!.Code.ShouldBe(SalesErrors.ReferenceTooLong);

    [Fact]
    public void Complete_InvalidArguments_Throw()
    {
        SaleLineSpec[] lines = [Line(1, 1m, 1m, 1m, 0m, 0m, 1m)];
        PaymentSpec[] payments = [Cash(1m)];
        Should.Throw<ArgumentException>(() => Sale.Complete(Guid.Empty, 1, SessionId, TestData.UserId, null, false, lines, payments, TestData.Today, TestData.Now));
        Should.Throw<ArgumentOutOfRangeException>(() => Sale.Complete(Guid.CreateVersion7(), 0, SessionId, TestData.UserId, null, false, lines, payments, TestData.Today, TestData.Now));
        Should.Throw<ArgumentException>(() => Sale.Complete(Guid.CreateVersion7(), 1, SessionId, TestData.UserId, null, false, lines, payments, TestData.Today, TestData.Now.ToOffset(TimeSpan.FromHours(2))));
    }

    private static DomainResult<Sale> Complete(bool pricesIncludeTax, SaleLineSpec[] lines, PaymentSpec[] payments)
        => Sale.Complete(Guid.CreateVersion7(), 1, SessionId, TestData.UserId, null, pricesIncludeTax, lines, payments, TestData.Today, TestData.Now);

    private static PaymentSpec Cash(decimal amount) => new(PaymentMethod.Cash, new Money(amount));

    private static SaleLineSpec Line(int lineNumber, decimal qty, decimal unitPrice, decimal subtotal, decimal discount, decimal tax, decimal total, SaleUnit unit = SaleUnit.Each)
        => new(lineNumber, Guid.CreateVersion7(), $"Item {lineNumber}", unit, new Quantity(qty), new Money(unitPrice), new Money(subtotal),
            new Money(discount), new Percentage(11m), new Money(tax), new Money(total), new Money(1.2345m));
}
