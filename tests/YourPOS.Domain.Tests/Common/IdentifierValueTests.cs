using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Domain.Tests.Common;

public sealed class IdentifierValueTests
{
    [Theory]
    [InlineData("  ab-12_x.Y ", "AB-12_X.Y")]
    [InlineData("A", "A")]
    public void SkuCreate_Valid_TrimsAndUppercases(string input, string expected)
        => Sku.Create(input).Value.Value.ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("AB 12")]
    [InlineData("AB/12")]
    [InlineData("حمد")]
    public void SkuCreate_Invalid_ReturnsInvalidSku(string? input)
        => Sku.Create(input).Error!.Code.ShouldBe(CatalogErrors.InvalidSku);

    [Fact]
    public void SkuCreate_TooLong_ReturnsInvalidSku()
    {
        Sku.Create(new string('A', 64)).IsSuccess.ShouldBeTrue();
        Sku.Create(new string('A', 65)).Error!.Code.ShouldBe(CatalogErrors.InvalidSku);
    }

    [Fact]
    public void SkuParse_Invalid_ThrowsFormatException() => Should.Throw<FormatException>(() => Sku.Parse("a b"));

    [Theory]
    [InlineData(" 5901234123457 ", "5901234123457")]
    [InlineData("ABC-123/x", "ABC-123/x")]
    public void BarcodeCreate_Valid_TrimsAndKeepsCase(string input, string expected)
        => BarcodeValue.Create(input).Value.Value.ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("12 34")]
    [InlineData("12\t34")]
    [InlineData("١٢٣")]
    [InlineData("é123")]
    public void BarcodeCreate_Invalid_ReturnsInvalidBarcode(string input)
        => BarcodeValue.Create(input).Error!.Code.ShouldBe(CatalogErrors.InvalidBarcode);

    [Fact]
    public void BarcodeCreate_LengthLimit_Enforced()
    {
        BarcodeValue.Create(new string('1', 64)).IsSuccess.ShouldBeTrue();
        BarcodeValue.Create(new string('1', 65)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Username_Equality_IsCaseInsensitive()
    {
        var a = Username.Create(" Admin ").Value;
        var b = Username.Create("ADMIN").Value;
        a.ShouldBe(b);
        a.GetHashCode().ShouldBe(b.GetHashCode());
        a.Value.ShouldBe("Admin");
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("  ab  ")]
    [InlineData("abc\u0001")]
    [InlineData(null)]
    public void UsernameCreate_Invalid_ReturnsInvalidUsername(string? input)
        => Username.Create(input).Error!.Code.ShouldBe(IdentityErrors.InvalidUsername);

    [Fact]
    public void UsernameCreate_LengthBounds_Enforced()
    {
        Username.Create("abc").IsSuccess.ShouldBeTrue();
        Username.Create(new string('a', 32)).IsSuccess.ShouldBeTrue();
        Username.Create(new string('a', 33)).IsFailure.ShouldBeTrue();
        Username.Create("مستخدم").IsSuccess.ShouldBeTrue();
    }
}
