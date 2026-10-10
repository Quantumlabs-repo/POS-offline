using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Localization;

public sealed class PluralRulesTests
{
    [Theory]
    [InlineData("0", PluralCategory.Zero)]
    [InlineData("1", PluralCategory.One)]
    [InlineData("2", PluralCategory.Two)]
    [InlineData("3", PluralCategory.Few)]
    [InlineData("10", PluralCategory.Few)]
    [InlineData("11", PluralCategory.Many)]
    [InlineData("99", PluralCategory.Many)]
    [InlineData("100", PluralCategory.Other)]
    [InlineData("101", PluralCategory.Other)]
    [InlineData("102", PluralCategory.Other)]
    [InlineData("103", PluralCategory.Few)]
    [InlineData("111", PluralCategory.Many)]
    [InlineData("1.5", PluralCategory.Other)]
    [InlineData("2.0", PluralCategory.Two)]
    [InlineData("-3", PluralCategory.Few)]
    public void Select_Arabic_FollowsCldr(string count, PluralCategory expected)
        => PluralRules.Select("ar", decimal.Parse(count, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(expected);

    [Theory]
    [InlineData("0", PluralCategory.Other)]
    [InlineData("1", PluralCategory.One)]
    [InlineData("2", PluralCategory.Other)]
    [InlineData("3", PluralCategory.Other)]
    [InlineData("10", PluralCategory.Other)]
    [InlineData("11", PluralCategory.Other)]
    [InlineData("99", PluralCategory.Other)]
    [InlineData("100", PluralCategory.Other)]
    [InlineData("101", PluralCategory.Other)]
    [InlineData("102", PluralCategory.Other)]
    [InlineData("1.5", PluralCategory.Other)]
    public void Select_English_FollowsCldr(string count, PluralCategory expected)
        => PluralRules.Select("en", decimal.Parse(count, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(expected);

    [Fact]
    public void Select_PseudoLocale_UsesEnglishRules()
        => PluralRules.Select(SupportedLanguages.PseudoLocaleMirrored, 2).ShouldBe(PluralCategory.Other);

    [Fact]
    public void KeySuffix_IsLowerCaseCldrName()
        => Enum.GetValues<PluralCategory>().Select(PluralRules.KeySuffix)
            .ShouldBe(["zero", "one", "two", "few", "many", "other"]);

    [Fact]
    public void CategoriesOf_MatchParityRule()
    {
        PluralRules.CategoriesOf("en").ShouldBe([PluralCategory.One, PluralCategory.Other]);
        PluralRules.CategoriesOf("ar").Count.ShouldBe(6);
    }

    [Fact]
    public void Plural_ExposesCountPlaceholder_UnlessArgsSupplyIt()
    {
        LocalizedText.Plural("X", 4).Args!["count"].ShouldBe(4m);
        LocalizedText.Plural("X", 4, new Dictionary<string, object> { ["count"] = "four", ["p"] = 1 }).Args!["count"].ShouldBe("four");
        LocalizedText.Plural("X", 4).PluralCount.ShouldBe(4m);
        LocalizedText.Of("X").PluralCount.ShouldBeNull();
    }
}
