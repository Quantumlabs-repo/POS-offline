using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Tests.Catalog;

public sealed class ProductTests
{
    [Fact]
    public void Create_SetsSearchNameAndZeroAverageCost()
    {
        var product = NewProduct(" أحمد  Cola ");

        product.Name.ShouldBe("أحمد  Cola");
        product.SearchName.ShouldBe("احمد cola");
        product.AverageCost.ShouldBe(Money.Zero);
        product.IsActive.ShouldBeTrue();
        product.Id.Version.ShouldBe(7);
        product.CreatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void Rename_UpdatesSearchName()
    {
        var product = NewProduct("Old");
        product.Rename("مدرسة", TestData.Now.AddDays(1));
        product.SearchName.ShouldBe("مدرسه");
        product.UpdatedAt.ShouldBe(TestData.Now.AddDays(1));
    }

    [Fact]
    public void Create_InvalidInput_Throws()
    {
        Should.Throw<ArgumentException>(() => NewProduct("  "));
        Should.Throw<ArgumentException>(() => NewProduct(new string('x', 201)));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Product.Create("x", null, null, SaleUnit.Each, new Money(-1m), Percentage.Zero, null, TestData.Now));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Product.Create("x", null, null, SaleUnit.Each, Money.Zero, Percentage.Zero, new Quantity(-1m), TestData.Now));
    }

    [Fact]
    public void AddBarcode_DuplicateWithinProduct_ReturnsDuplicateBarcode()
    {
        var product = NewProduct("Milk");
        var code = BarcodeValue.Parse("5901234123457");

        var barcode = product.AddBarcode(code, TestData.Now).Value;
        barcode.ProductId.ShouldBe(product.Id);
        product.AddBarcode(code, TestData.Now).Error!.Code.ShouldBe(CatalogErrors.DuplicateBarcode);
        product.Barcodes.Count.ShouldBe(1);
    }

    [Fact]
    public void RemoveBarcode_RemovesOrReportsMissing()
    {
        var product = NewProduct("Milk");
        var code = BarcodeValue.Parse("123");
        product.AddBarcode(code, TestData.Now);

        product.RemoveBarcode(code, TestData.Now).IsSuccess.ShouldBeTrue();
        product.Barcodes.ShouldBeEmpty();
        product.RemoveBarcode(code, TestData.Now).Error!.Code.ShouldBe(CatalogErrors.BarcodeNotFound);
    }

    [Fact]
    public void Deactivate_ThenActivate_TogglesFlag()
    {
        var product = NewProduct("Milk");
        product.Deactivate(TestData.Now);
        product.IsActive.ShouldBeFalse();
        product.Activate(TestData.Now);
        product.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Category_Create_TrimsName()
    {
        var category = Category.Create(" Drinks ", TestData.Now);
        category.Name.ShouldBe("Drinks");
        Should.Throw<ArgumentException>(() => Category.Create(" ", TestData.Now));
    }

    private static Product NewProduct(string name)
        => Product.Create(name, Sku.Parse("SKU-1"), null, SaleUnit.Each, new Money(1.5m), new Percentage(11m), null, TestData.Now);
}
