using YourPOS.Domain.Documents;

namespace YourPOS.Domain.Tests.Documents;

public sealed class DocumentNumberTests
{
    [Theory]
    [InlineData(DocumentKind.Sale, 123, "S-000123")]
    [InlineData(DocumentKind.Return, 9, "R-000009")]
    [InlineData(DocumentKind.Purchase, 45, "P-000045")]
    [InlineData(DocumentKind.Sale, 1234567, "S-1234567")]
    public void Format_PadsToSixWesternDigits(DocumentKind kind, long value, string expected)
        => new DocumentNumber(kind, value).Format().ShouldBe(expected);

    [Fact]
    public void Format_IgnoresCurrentCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
            new DocumentNumber(DocumentKind.Sale, 42).ToString().ShouldBe("S-000042");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_NonPositive_Throws(long value)
        => Should.Throw<ArgumentOutOfRangeException>(() => new DocumentNumber(DocumentKind.Sale, value));

    [Theory]
    [InlineData("S-000123", DocumentKind.Sale, 123)]
    [InlineData(" r-9 ", DocumentKind.Return, 9)]
    [InlineData("P-1234567", DocumentKind.Purchase, 1234567)]
    public void TryParse_Valid_Parses(string text, DocumentKind kind, long value)
    {
        DocumentNumber.TryParse(text, out var number).ShouldBeTrue();
        number.ShouldBe(new DocumentNumber(kind, value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("S-")]
    [InlineData("S000123")]
    [InlineData("X-000123")]
    [InlineData("S-000000")]
    [InlineData("S-12a")]
    [InlineData("S--12")]
    [InlineData("S-١٢٣")]
    [InlineData("S-9999999999999999999")]
    public void TryParse_Invalid_Fails(string? text) => DocumentNumber.TryParse(text, out _).ShouldBeFalse();

    [Fact]
    public void FormatThenParse_RoundTrips()
    {
        var number = new DocumentNumber(DocumentKind.Purchase, 77);
        DocumentNumber.TryParse(number.Format(), out var parsed).ShouldBeTrue();
        parsed.ShouldBe(number);
    }
}
