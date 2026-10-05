using YourPOS.Domain.Common;
using YourPOS.Domain.Purchasing;

namespace YourPOS.Domain.Tests.Purchasing;

public sealed class PurchaseReceiveTests
{
    private static readonly Guid SupplierId = Guid.CreateVersion7();

    [Fact]
    public void Receive_Valid_TotalIsSumOfLines()
    {
        var purchase = Receive([Line(1, 10m, 1.2345m, 12.35m), Line(2, 2.5m, 4m, 10m)], " INV-77 ", "  ").Value;

        purchase.Number.ShouldBe(5);
        purchase.TotalCost.ShouldBe(new Money(22.35m));
        purchase.SupplierInvoiceRef.ShouldBe("INV-77");
        purchase.Notes.ShouldBeNull();
        purchase.Items.Select(i => (int)i.LineNumber).ShouldBe([1, 2]);
        purchase.Items.ShouldAllBe(i => i.PurchaseId == purchase.Id);
    }

    [Fact]
    public void Receive_NoLines_ReturnsNoLines() => Receive([]).Error!.Code.ShouldBe(PurchasingErrors.NoLines);

    [Fact]
    public void Receive_BadNumbering_ReturnsInvalidLineNumbering()
        => Receive([Line(1, 1m, 1m, 1m), Line(3, 1m, 1m, 1m)]).Error!.Code.ShouldBe(PurchasingErrors.InvalidLineNumbering);

    [Fact]
    public void Receive_NonPositiveQuantity_ReturnsQuantityNotPositive()
        => Receive([Line(1, 0m, 1m, 0m)]).Error!.Code.ShouldBe(PurchasingErrors.QuantityNotPositive);

    [Fact]
    public void Receive_NegativeCost_ReturnsNegativeAmount()
        => Receive([Line(1, 1m, -1m, 0m)]).Error!.Code.ShouldBe(PurchasingErrors.NegativeAmount);

    [Fact]
    public void Receive_LongInvoiceRef_ReturnsError()
        => Receive([Line(1, 1m, 1m, 1m)], new string('i', 65)).Error!.Code.ShouldBe(PurchasingErrors.InvoiceReferenceTooLong);

    [Fact]
    public void Receive_LongNotes_ReturnsError()
        => Receive([Line(1, 1m, 1m, 1m)], null, new string('n', 2001)).Error!.Code.ShouldBe(PurchasingErrors.NotesTooLong);

    private static DomainResult<Purchase> Receive(PurchaseLineSpec[] lines, string? invoiceRef = null, string? notes = null)
        => Purchase.Receive(5, SupplierId, invoiceRef, TestData.Today, lines, TestData.UserId, notes, TestData.Today, TestData.Now);

    private static PurchaseLineSpec Line(int lineNumber, decimal qty, decimal unitCost, decimal total)
        => new(lineNumber, Guid.CreateVersion7(), new Quantity(qty), new Money(unitCost), new Money(total));
}
