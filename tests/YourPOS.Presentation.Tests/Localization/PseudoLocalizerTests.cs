using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Localization;

public sealed class PseudoLocalizerTests
{
    [Theory]
    [InlineData("Save")]
    [InlineData("Complete sale")]
    [InlineData("The receipt printer is offline. The sale was saved.")]
    public void Transform_ExpandsByAtLeastFortyPercent_AndBrackets(string text)
    {
        var pseudo = PseudoLocalizer.Transform(text);

        pseudo.Length.ShouldBeGreaterThanOrEqualTo((int)Math.Ceiling(text.Length * 1.4));
        pseudo.ShouldStartWith("[");
        pseudo.ShouldEndWith("]");
    }

    [Fact]
    public void Transform_AccentsEveryAsciiLetter()
    {
        var pseudo = PseudoLocalizer.Transform("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ");

        pseudo.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z').ShouldBeFalse();
    }

    [Fact]
    public void Transform_PreservesPlaceholdersAndEscapes()
    {
        var pseudo = PseudoLocalizer.Transform("Added {product}, {quantity:0.000} x {0} {{literal}}");

        pseudo.ShouldContain("{product}");
        pseudo.ShouldContain("{quantity:0.000}");
        pseudo.ShouldContain("{0}");
        pseudo.ShouldContain("{{");
        pseudo.ShouldContain("}}");
        pseudo.ShouldNotContain("literal");
    }

    [Fact]
    public void Transform_KeepsDigitsAndPunctuation() => PseudoLocalizer.Transform("F12 - 11%").ShouldContain("12 - 11%");

    [Fact]
    public void Transform_Empty_StaysEmpty() => PseudoLocalizer.Transform(string.Empty).ShouldBe(string.Empty);
}
