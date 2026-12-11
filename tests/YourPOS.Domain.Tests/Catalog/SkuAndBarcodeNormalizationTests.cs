using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Domain.Tests.Catalog;

/// <summary>
/// SKU and barcode rules (ARCHITECTURE §4.2, DATABASE §3.1) not already covered by
/// <see cref="Tests.Common.IdentifierValueTests"/>, plus the per-product barcode cap.
/// </summary>
public sealed class SkuAndBarcodeNormalizationTests
{
    [Theory]
    [InlineData("abc", "ABC")]
    [InlineData("0123456789", "0123456789")]
    [InlineData("-_.", "-_.")]
    [InlineData("\tcola-1.5l\r\n", "COLA-1.5L")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    public void SkuCreate_AllowedCharset_NormalizesToUpper(string input, string expected)
        => Sku.Create(input).Value.Value.ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("AB\t12")]
    [InlineData("AB#1")]
    [InlineData("AB+1")]
    [InlineData("AB@1")]
    [InlineData("AB,1")]
    [InlineData("AB:1")]
    [InlineData("A'B")]
    [InlineData("سكر-1")]
    [InlineData("SKU-١٢٣")]
    [InlineData("ÉCLAIR")]
    [InlineData("ß")]
    [InlineData("AB 1")]
    public void SkuCreate_DisallowedCharacters_ReturnsInvalidSku(string input)
        => Sku.Create(input).Error!.Code.ShouldBe(CatalogErrors.InvalidSku);

    [Fact]
    public void SkuCreate_LengthIsMeasuredAfterTrim()
    {
        Sku.Create("  " + new string('a', Sku.MaxLength) + "  ").Value.Value.ShouldBe(new string('A', Sku.MaxLength));
        Sku.Create(" " + new string('a', Sku.MaxLength + 1) + " ").Error!.Code.ShouldBe(CatalogErrors.InvalidSku);
    }

    [Fact]
    public void Sku_EqualityFollowsNormalizedValue()
        => Sku.Create(" ab-1 ").Value.ShouldBe(Sku.Parse("AB-1"));

    [Theory]
    [InlineData("\t123\r\n", "123")]
    [InlineData("5901234123457\r", "5901234123457")]
    [InlineData("5901234123457\n", "5901234123457")]
    [InlineData("  4006381333931  ", "4006381333931")]
    [InlineData("!", "!")]
    [InlineData("~", "~")]
    [InlineData("!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~", "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~")]
    [InlineData("abcXYZ", "abcXYZ")]
    public void BarcodeCreate_TrimsEndsOnlyAndAcceptsPrintableAscii(string input, string expected)
        => BarcodeValue.Create(input).Value.Value.ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("\r\n")]
    [InlineData("12\r34")]
    [InlineData("12\n34")]
    [InlineData("12\u000034")]
    [InlineData("12\u001B34")]
    [InlineData("12\u007F34")]
    [InlineData("12 34")]
    [InlineData("۱۲۳")]
    [InlineData("12٣")]
    [InlineData("١٢٣٤٥٦٧٨٩٠")]
    [InlineData("ABC€")]
    [InlineData("１２３")]
    public void BarcodeCreate_InnerWhitespaceControlOrNonAscii_ReturnsInvalidBarcode(string? input)
        => BarcodeValue.Create(input).Error!.Code.ShouldBe(CatalogErrors.InvalidBarcode);

    [Fact]
    public void BarcodeCreate_LengthIsMeasuredAfterTrim()
    {
        BarcodeValue.Create("\t" + new string('7', BarcodeValue.MaxLength) + "\r\n").Value.Value.Length.ShouldBe(BarcodeValue.MaxLength);
        BarcodeValue.Create(new string('7', BarcodeValue.MaxLength + 1) + "\r\n").Error!.Code.ShouldBe(CatalogErrors.InvalidBarcode);
    }

    [Fact]
    public void BarcodeParse_Invalid_ThrowsFormatException()
        => Should.Throw<FormatException>(() => BarcodeValue.Parse("12 34"));

    [Fact]
    public void BarcodeValue_IsCaseSensitive()
        => BarcodeValue.Parse("abc").ShouldNotBe(BarcodeValue.Parse("ABC"));

    [Fact]
    public void AddBarcode_AtMaxBarcodes_ReturnsTooManyBarcodesAndChangesNothing()
    {
        var product = NewProduct();
        for (var i = 0; i < Product.MaxBarcodes; i++)
        {
            product.AddBarcode(BarcodeValue.Parse($"CODE-{i}"), TestData.Now).IsSuccess.ShouldBeTrue();
        }

        var later = TestData.Now.AddMinutes(5);
        var result = product.AddBarcode(BarcodeValue.Parse("ONE-TOO-MANY"), later);

        result.Error!.Code.ShouldBe(CatalogErrors.TooManyBarcodes);
        product.Barcodes.Count.ShouldBe(Product.MaxBarcodes);
        product.UpdatedAt.ShouldBe(TestData.Now);
    }

    [Fact]
    public void AddBarcode_AtMaxBarcodes_DuplicateStillReportsDuplicate()
    {
        var product = NewProduct();
        for (var i = 0; i < Product.MaxBarcodes; i++)
        {
            product.AddBarcode(BarcodeValue.Parse($"CODE-{i}"), TestData.Now);
        }

        product.AddBarcode(BarcodeValue.Parse("CODE-0"), TestData.Now).Error!.Code.ShouldBe(CatalogErrors.DuplicateBarcode);
    }

    [Fact]
    public void AddBarcode_AfterRemovalBelowCap_Succeeds()
    {
        var product = NewProduct();
        for (var i = 0; i < Product.MaxBarcodes; i++)
        {
            product.AddBarcode(BarcodeValue.Parse($"CODE-{i}"), TestData.Now);
        }

        product.RemoveBarcode(BarcodeValue.Parse("CODE-3"), TestData.Now).IsSuccess.ShouldBeTrue();
        product.AddBarcode(BarcodeValue.Parse("CODE-NEW"), TestData.Now).IsSuccess.ShouldBeTrue();
        product.Barcodes.Count.ShouldBe(Product.MaxBarcodes);
    }

    [Fact]
    public void AddBarcode_DefaultValue_Throws()
        => Should.Throw<ArgumentNullException>(() => NewProduct().AddBarcode(default, TestData.Now));

    private static Product NewProduct()
        => Product.Create("Water", null, null, SaleUnit.Each, new Money(0.5m), Percentage.Zero, null, TestData.Now);
}
