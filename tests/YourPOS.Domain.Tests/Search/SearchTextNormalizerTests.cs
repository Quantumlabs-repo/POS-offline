using YourPOS.Domain.Search;

namespace YourPOS.Domain.Tests.Search;

public sealed class SearchTextNormalizerTests
{
    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("إحمد", "احمد")]
    [InlineData("آمنة", "امنه")]
    [InlineData("ٱلله", "الله")]
    [InlineData("مدرسة", "مدرسه")]
    [InlineData("مستشفى", "مستشفي")]
    [InlineData("عـــربي", "عربي")]
    [InlineData("مُحَمَّد", "محمد")]
    [InlineData("كِتَابٌ", "كتاب")]
    [InlineData("رحمٰن", "رحمن")]
    [InlineData("Coca-COLA", "coca-cola")]
    [InlineData("  Pepsi \t  Max\n500ml ", "pepsi max 500ml")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Normalize_AppliesDatabaseRules(string input, string expected)
        => SearchTextNormalizer.Normalize(input).ShouldBe(expected);

    [Fact]
    public void Normalize_AlefVariants_AllMatch()
    {
        var expected = SearchTextNormalizer.Normalize("احمد");
        SearchTextNormalizer.Normalize("أحمد").ShouldBe(expected);
        SearchTextNormalizer.Normalize("إحمد").ShouldBe(expected);
        SearchTextNormalizer.Normalize("آحمد").ShouldBe(expected);
        SearchTextNormalizer.Normalize("ٱحمد").ShouldBe(expected);
    }

    [Fact]
    public void Normalize_DecomposedInput_ComposesFirst()
    {
        // Alef (U+0627) + hamza above (U+0654) composes to U+0623 under NFC, which then maps to bare alef.
        SearchTextNormalizer.Normalize("أحمد").ShouldBe("احمد");
        // Latin e + combining acute composes to é and is kept.
        SearchTextNormalizer.Normalize("Café").ShouldBe("café");
    }

    [Theory]
    [InlineData("ـ abc")]
    [InlineData("a ً b")]
    [InlineData("abc ٰ")]
    public void Normalize_RemovedMarksBetweenSpaces_LeaveNoExtraSpaces(string input)
    {
        var result = SearchTextNormalizer.Normalize(input);
        result.ShouldNotStartWith(" ");
        result.ShouldNotEndWith(" ");
        result.ShouldNotContain("  ");
    }

    [Fact]
    public void Normalize_EveryRemovedCodePoint_IsRemoved()
    {
        var removed = new List<char> { 'ـ', 'ٰ' };
        for (var c = 'ً'; c <= 'ٟ'; c++)
        {
            removed.Add(c);
        }

        foreach (var mark in removed)
        {
            SearchTextNormalizer.Normalize("ب" + mark + "ت").ShouldBe("بت", $"U+{(int)mark:X4}");
        }
    }

    [Theory]
    [InlineData("أَحْمَد  إبراهيم ")]
    [InlineData(" ـمدرسةُ  الـنور ")]
    [InlineData("ÀÉÎ  Õü ـ x")]
    [InlineData("مستشفى ٱلشفاء")]
    public void Normalize_IsIdempotent(string input)
    {
        var once = SearchTextNormalizer.Normalize(input);
        SearchTextNormalizer.Normalize(once).ShouldBe(once);
    }

    [Fact]
    public void Normalize_Null_Throws() => Should.Throw<ArgumentNullException>(() => SearchTextNormalizer.Normalize(null!));
}
