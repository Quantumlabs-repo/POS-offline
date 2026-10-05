using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;
using YourPOS.Infrastructure.Persistence.Conversion;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class ConversionTests
{
    [Fact]
    public void Enum_converter_writes_upper_snake_codes_and_round_trips_every_member()
    {
        AssertRoundTrip<SaleUnit>();
        AssertRoundTrip<StockMovementType>();
        AssertRoundTrip<PaymentMethod>();
        AssertRoundTrip<RefundMethod>();
        AssertRoundTrip<PaymentSource>();
        AssertRoundTrip<CashSessionStatus>();
        AssertRoundTrip<CashMovementType>();
        AssertRoundTrip<DocumentKind>();
        AssertRoundTrip<AuditOutcome>();
        AssertRoundTrip<DocumentNumberRetirementReason>();

        var converter = new EnumCodeConverter<StockMovementType>();
        converter.ConvertToProvider(StockMovementType.InitialStock).ShouldBe("INITIAL_STOCK");
        converter.ConvertToProvider(StockMovementType.Sale).ShouldBe("SALE");
        new EnumCodeConverter<PaymentSource>().ConvertToProvider(PaymentSource.CashDrawer).ShouldBe("CASH_DRAWER");
        new EnumCodeConverter<SaleUnit>().ConvertToProvider(SaleUnit.Kg).ShouldBe("KG");
    }

    [Fact]
    public void Enum_converter_rejects_unknown_or_differently_cased_codes()
    {
        var converter = new EnumCodeConverter<PaymentMethod>();

        Should.Throw<FormatException>(() => converter.ConvertFromProvider("Cash"));
        Should.Throw<FormatException>(() => converter.ConvertFromProvider("CHEQUE"));
    }

    [Fact]
    public void Value_objects_round_trip_through_their_converters()
    {
        new MoneyConverter().ConvertFromProvider(12.3400m).ShouldBe(new Money(12.34m));
        new MoneyConverter().ConvertToProvider(new Money(-0.0001m)).ShouldBe(-0.0001m);
        new QuantityConverter().ConvertFromProvider(1.500m).ShouldBe(new Quantity(1.5m));
        new PercentageConverter().ConvertFromProvider(11.0000m).ShouldBe(new Percentage(11m));
        new SkuConverter().ConvertFromProvider("AB-1").ShouldBe(Sku.Parse("ab-1"));
        new BarcodeValueConverter().ConvertToProvider(BarcodeValue.Parse(" 123 ")).ShouldBe("123");
        ((Username)new UsernameConverter().ConvertFromProvider("Owner")!).Value.ShouldBe("Owner");

        // A stored value that violates the type's rules fails loudly instead of rehydrating garbage.
        Should.Throw<ArgumentOutOfRangeException>(() => new PercentageConverter().ConvertFromProvider(101m));
        Should.Throw<FormatException>(() => new BarcodeValueConverter().ConvertFromProvider("has space"));
    }

    [Fact]
    public void Username_change_tracking_detects_a_case_only_rename()
    {
        var comparer = new UsernameOrdinalComparer();

        comparer.Equals(Username.Parse("bob"), Username.Parse("Bob")).ShouldBeFalse();
        comparer.Equals(Username.Parse("bob"), Username.Parse("bob")).ShouldBeTrue();
    }

    private static void AssertRoundTrip<TEnum>()
        where TEnum : struct, Enum
    {
        var converter = new EnumCodeConverter<TEnum>();
        foreach (var value in Enum.GetValues<TEnum>())
        {
            var code = (string)converter.ConvertToProvider(value)!;
            code.ShouldBe(EnumCode.ToCode(value));
            code.ShouldMatch("^[A-Z]+(_[A-Z]+)*$");
            converter.ConvertFromProvider(code).ShouldBe(value);
        }
    }
}
