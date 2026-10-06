using YourPOS.Domain.Search;

namespace YourPOS.Domain.Tests.Search;

public sealed class PhoneDigitsNormalizerTests
{
    [Theory]
    [InlineData("03123456", "03123456")]
    [InlineData("03-123 456", "03123456")]
    [InlineData("(03) 123.456", "03123456")]
    [InlineData("+961 3 123 456", "9613123456")]
    [InlineData("٠٣١٢٣٤٥٦", "03123456")] // ٠٣١٢٣٤٥٦ Arabic-Indic
    [InlineData("۰۳ ۱۲۳", "03123")]                      // ۰۳ ۱۲۳ Extended Arabic-Indic / Persian
    [InlineData("٠٩۰۹", "0909")]                               // range ends of both scripts
    [InlineData("+٩٦١-3-12x34", "96131234")]                        // mixed scripts, separators and letters
    [InlineData("tel: 01\t23\n45", "012345")]
    public void Normalize_KeepsDigitsAndConvertsArabicDigits(string input, string expected)
        => PhoneDigitsNormalizer.Normalize(input).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+ - ( ) .")]
    [InlineData("ext")]
    [InlineData("０１०")] // fullwidth and Devanagari digits are not converted
    public void Normalize_WithoutSupportedDigits_ReturnsNull(string? input)
        => PhoneDigitsNormalizer.Normalize(input).ShouldBeNull();

    [Fact]
    public void Normalize_IsIdempotent_AndOnlyAsciiDigits()
    {
        var once = PhoneDigitsNormalizer.Normalize("+٩٦١ (3) ۱۲-34");
        once.ShouldBe("96131234");
        PhoneDigitsNormalizer.Normalize(once).ShouldBe(once);
        once!.ShouldAllBe(c => c >= '0' && c <= '9');
    }

    [Fact]
    public void Normalize_LongInput_KeepsEveryDigit()
    {
        var input = string.Concat(Enumerable.Repeat("١-", 400));
        PhoneDigitsNormalizer.Normalize(input).ShouldBe(new string('1', 400));
    }
}
