using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;

namespace YourPOS.Domain.Tests.Common;

/// <summary>The codes must equal the DATABASE.md CHECK lists exactly.</summary>
public sealed class EnumCodeTests
{
    [Fact]
    public void Codes_MatchDatabaseCheckLists()
    {
        EnumCode.AllCodes<StockMovementType>().ShouldBe(["PURCHASE", "SALE", "RETURN", "ADJUSTMENT", "DAMAGE", "INITIAL_STOCK"]);
        EnumCode.AllCodes<SaleUnit>().ShouldBe(["EACH", "KG", "L", "M"]);
        EnumCode.AllCodes<PaymentMethod>().ShouldBe(["CASH", "CARD"]);
        EnumCode.AllCodes<RefundMethod>().ShouldBe(["CASH", "CARD"]);
        EnumCode.AllCodes<PaymentSource>().ShouldBe(["CASH_DRAWER", "OTHER"]);
        EnumCode.AllCodes<CashSessionStatus>().ShouldBe(["OPEN", "CLOSED"]);
        EnumCode.AllCodes<CashMovementType>().ShouldBe(["CASH_IN", "CASH_OUT", "EXPENSE_PAYOUT", "EXPENSE_VOID"]);
    }

    [Fact]
    public void ParseAndToCode_RoundTrip()
    {
        EnumCode.ToCode(StockMovementType.InitialStock).ShouldBe("INITIAL_STOCK");
        EnumCode.Parse<StockMovementType>("INITIAL_STOCK").ShouldBe(StockMovementType.InitialStock);
    }

    [Theory]
    [InlineData("initial_stock")]
    [InlineData("InitialStock")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_NonCanonical_Fails(string? code)
        => EnumCode.TryParse<StockMovementType>(code, out _).ShouldBeFalse();

    [Fact]
    public void ToCode_UndefinedValue_Throws()
        => Should.Throw<ArgumentOutOfRangeException>(() => EnumCode.ToCode((SaleUnit)42));

    [Theory]
    [InlineData("HTTPServer", "HTTP_SERVER")]
    [InlineData("Version2Value", "VERSION2_VALUE")]
    public void ToUpperSnake_Acronyms_Split(string input, string expected)
        => EnumCode.ToUpperSnake(input).ShouldBe(expected);
}
