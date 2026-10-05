using YourPOS.Domain.Common;
using YourPOS.Domain.Returns;

namespace YourPOS.Domain.Tests.Returns;

public sealed class ReturnCreateTests
{
    private static readonly Guid SaleId = Guid.CreateVersion7();
    private static readonly Guid SessionId = Guid.CreateVersion7();

    [Fact]
    public void Create_Valid_TotalsAreSumsOfLines()
    {
        var result = Create("  damaged box ", [Line(1, 1m, 5.55m, 0.55m, true), Line(2, 2m, 4m, 0.4m, false)]).Value;

        result.Number.ShouldBe(3);
        result.SaleId.ShouldBe(SaleId);
        result.CashSessionId.ShouldBe(SessionId);
        result.Reason.ShouldBe("damaged box");
        result.RefundMethod.ShouldBe(RefundMethod.Cash);
        result.RefundTotal.ShouldBe(new Money(9.55m));
        result.TaxTotal.ShouldBe(new Money(0.95m));
        result.Items.Select(i => i.Restocked).ShouldBe([true, false]);
        result.Items.ShouldAllBe(i => i.ReturnId == result.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Create_MissingReason_ReturnsReasonRequired(string? reason)
        => Create(reason, [Line(1, 1m, 1m, 0m, true)]).Error!.Code.ShouldBe(ReturnsErrors.ReasonRequired);

    [Fact]
    public void Create_ReasonTooLong_ReturnsReasonTooLong()
        => Create(new string('r', 501), [Line(1, 1m, 1m, 0m, true)]).Error!.Code.ShouldBe(ReturnsErrors.ReasonTooLong);

    [Fact]
    public void Create_NoLines_ReturnsNoLines() => Create("x", []).Error!.Code.ShouldBe(ReturnsErrors.NoLines);

    [Fact]
    public void Create_BadNumbering_ReturnsInvalidLineNumbering()
        => Create("x", [Line(2, 1m, 1m, 0m, true)]).Error!.Code.ShouldBe(ReturnsErrors.InvalidLineNumbering);

    [Fact]
    public void Create_NonPositiveQuantity_ReturnsQuantityNotPositive()
        => Create("x", [Line(1, 0m, 1m, 0m, true)]).Error!.Code.ShouldBe(ReturnsErrors.QuantityNotPositive);

    [Fact]
    public void Create_NegativeRefund_ReturnsNegativeAmount()
        => Create("x", [Line(1, 1m, -1m, 0m, true)]).Error!.Code.ShouldBe(ReturnsErrors.NegativeAmount);

    private static DomainResult<Return> Create(string? reason, ReturnLineSpec[] lines)
        => Return.Create(3, SaleId, SessionId, TestData.UserId, reason, RefundMethod.Cash, lines, TestData.Today, TestData.Now);

    private static ReturnLineSpec Line(int lineNumber, decimal qty, decimal refund, decimal tax, bool restocked)
        => new(lineNumber, Guid.CreateVersion7(), Guid.CreateVersion7(), new Quantity(qty), new Money(refund), new Money(tax), restocked);
}
