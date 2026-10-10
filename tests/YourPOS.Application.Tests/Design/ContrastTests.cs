namespace YourPOS.Application.Tests.Design;

/// <summary>
/// DESIGN-SYSTEM §5.2 / §12.3 contrast gate: every token has its documented value, and every foreground/background pair the
/// shell uses meets WCAG 2.x (4.5:1 text, 3:1 non-text and focus). Disabled text is exempt (inactive component, §5.2).
/// </summary>
public sealed class ContrastTests
{
    private static readonly IReadOnlyDictionary<string, string> Tokens = ColorTokens.Load();

    /// <summary>The §5.2 table. A change here is a change to the design system: update the document in the same commit.</summary>
    private static readonly (string Token, string Hex)[] Documented =
    [
        ("Color.Surface.Canvas", "#F3F5F8"), ("Color.Surface.Base", "#FFFFFF"), ("Color.Surface.Panel", "#E8ECF1"),
        ("Color.Surface.Hover", "#EEF1F5"), ("Color.Surface.Pressed", "#E2E7ED"), ("Color.Surface.Selected", "#DBE5FB"),
        ("Color.Surface.Disabled", "#EEF1F5"), ("Color.Surface.Slab", "#141A23"), ("Color.Highlight.Added", "#FFF0D2"),
        ("Color.Text.Primary", "#151A21"), ("Color.Text.Secondary", "#475160"), ("Color.Text.Muted", "#5B6573"),
        ("Color.Text.Disabled", "#8C95A2"), ("Color.Text.OnAccent", "#FFFFFF"), ("Color.Text.OnDanger", "#FFFFFF"),
        ("Color.Text.OnSlab", "#FFFFFF"), ("Color.Text.OnSlab.Secondary", "#AEB8C5"),
        ("Color.Border.Subtle", "#D4DAE2"), ("Color.Border.Control", "#7D8796"), ("Color.Border.ControlHover", "#475160"),
        ("Color.Accent", "#2046C8"), ("Color.Accent.Hover", "#1A3AAB"), ("Color.Accent.Pressed", "#15308C"),
        ("Color.Accent.Subtle", "#E6ECFB"), ("Color.Focus", "#15308C"),
        ("Color.Status.Success", "#12703A"), ("Color.Status.Success.Subtle", "#E2F3E8"), ("Color.Status.Success.Fill", "#12703A"),
        ("Color.Status.Warning", "#8A5300"), ("Color.Status.Warning.Subtle", "#FFF0D2"), ("Color.Status.Warning.Fill", "#F2B13A"),
        ("Color.Status.Warning.OnFill", "#2B1D00"),
        ("Color.Status.Danger", "#B42318"), ("Color.Status.Danger.Subtle", "#FCE8E6"), ("Color.Status.Danger.Fill", "#B42318"),
        ("Color.Status.Danger.Fill.Hover", "#962015"), ("Color.Status.Danger.Fill.Pressed", "#7C1A11"),
        ("Color.Status.Info", "#1F5BA8"), ("Color.Status.Info.Subtle", "#E3EDFA"),
        ("Color.Money.Change.OnSlab", "#6FD99A"), ("Color.Money.Negative.OnSlab", "#FF9C8F"),
        ("Color.Banner.Restricted", "#8F1D14"),
    ];

    private static readonly string[] Surfaces = ["Color.Surface.Base", "Color.Surface.Canvas", "Color.Surface.Panel", "Color.Surface.Selected"];

    public static TheoryData<string, string> DocumentedValues => new(Documented.Select(d => (d.Token, d.Hex)));

    public static TheoryData<string, string, double> TextPairs()
    {
        var pairs = new List<(string Fg, string Bg, double Min)>();
        foreach (var text in new[] { "Color.Text.Primary", "Color.Text.Secondary", "Color.Text.Muted", "Color.Accent", "Color.Link" })
        {
            pairs.AddRange(Surfaces.Select(surface => (text, surface, 4.5)));
        }

        pairs.AddRange(Surfaces.Select(surface => ("Color.Focus", surface, 3.0)));
        pairs.AddRange(new[] { "Color.Surface.Base", "Color.Surface.Canvas", "Color.Surface.Panel" }.Select(surface => ("Color.Border.Control", surface, 3.0)));
        pairs.AddRange(new[] { "Color.Border.ControlHover" }.Select(surface => (surface, "Color.Surface.Base", 4.5)));

        // Solid fills with their text.
        pairs.AddRange(
        [
            ("Color.Text.OnAccent", "Color.Accent", 4.5), ("Color.Text.OnAccent", "Color.Accent.Hover", 4.5), ("Color.Text.OnAccent", "Color.Accent.Pressed", 4.5),
            ("Color.Text.OnDanger", "Color.Status.Danger.Fill", 4.5), ("Color.Text.OnDanger", "Color.Status.Danger.Fill.Hover", 4.5),
            ("Color.Text.OnDanger", "Color.Status.Danger.Fill.Pressed", 4.5), ("Color.Text.OnAccent", "Color.Status.Success.Fill", 4.5),
            ("Color.Status.Warning.OnFill", "Color.Status.Warning.Fill", 4.5),
            ("Color.Text.OnSelected", "Color.Surface.Selected", 4.5),
        ]);

        // Accent as text on its subtle fill, and primary text on every subtle fill.
        pairs.Add(("Color.Accent", "Color.Accent.Subtle", 4.5));
        pairs.AddRange(new[] { "Color.Accent.Subtle", "Color.Status.Success.Subtle", "Color.Status.Warning.Subtle", "Color.Status.Danger.Subtle", "Color.Status.Info.Subtle", "Color.Surface.Hover", "Color.Surface.Pressed" }
            .Select(background => ("Color.Text.Primary", background, 4.5)));

        // Status foregrounds on the page surfaces and on their own subtle background.
        foreach (var role in new[] { "Success", "Warning", "Danger", "Info" })
        {
            pairs.Add(($"Color.Status.{role}", "Color.Surface.Base", 4.5));
            pairs.Add(($"Color.Status.{role}", $"Color.Status.{role}.Subtle", 4.5));
        }

        // Money.
        pairs.AddRange(
        [
            ("Color.Money.Negative", "Color.Surface.Base", 4.5), ("Color.Money.Positive", "Color.Surface.Base", 4.5),
            ("Color.Money.Negative", "Color.Surface.Panel", 4.5),
        ]);

        // Dark slab and license banners.
        pairs.AddRange(
        [
            ("Color.Text.OnSlab", "Color.Surface.Slab", 4.5), ("Color.Text.OnSlab.Secondary", "Color.Surface.Slab", 4.5),
            ("Color.Money.Change.OnSlab", "Color.Surface.Slab", 4.5), ("Color.Money.Negative.OnSlab", "Color.Surface.Slab", 4.5),
            ("Color.Text.OnBanner.Restricted", "Color.Banner.Restricted", 4.5),
        ]);

        return new(pairs.Select(pair => (pair.Fg, pair.Bg, pair.Min)));
    }

    [Theory]
    [MemberData(nameof(DocumentedValues))]
    public void Token_HasTheDocumentedHex(string token, string expected)
    {
        Tokens.ShouldContainKey(token);
        Tokens[token].ShouldBe(expected, StringCompareShould.IgnoreCase);
    }

    [Theory]
    [MemberData(nameof(TextPairs))]
    public void Pair_MeetsItsWcagThreshold(string foreground, string background, double minimum)
    {
        Tokens.ShouldContainKey(foreground);
        Tokens.ShouldContainKey(background);

        var ratio = ContrastMath.Ratio(Tokens[foreground], Tokens[background]);

        ratio.ShouldBeGreaterThanOrEqualTo(minimum, $"{foreground} on {background}: {ratio:0.00}:1, needs {minimum}:1");
    }

    [Fact]
    public void Money_AliasesFollowTheirSources()
    {
        Tokens["Color.Money.Default"].ShouldBe(Tokens["Color.Text.Primary"], StringCompareShould.IgnoreCase);
        Tokens["Color.Money.Negative"].ShouldBe(Tokens["Color.Status.Danger"], StringCompareShould.IgnoreCase);
        Tokens["Color.Money.Positive"].ShouldBe(Tokens["Color.Status.Success"], StringCompareShould.IgnoreCase);
    }

    [Fact]
    public void GraceBanner_IsWarningFillWithDarkText_AndWarningBannerIsTheSubtleFill()
    {
        ContrastMath.Ratio(Tokens["Color.Text.Primary"], Tokens["Color.Status.Warning.Subtle"]).ShouldBeGreaterThan(15.0);
        ContrastMath.Ratio(Tokens["Color.Status.Warning.OnFill"], Tokens["Color.Status.Warning.Fill"]).ShouldBeGreaterThan(8.0);
    }

    [Fact]
    public void FocusRing_OnTheAccentButton_IsDrawnOutside_BecauseItIsLowContrastAgainstTheButton()
        => ContrastMath.Ratio(Tokens["Color.Focus"], Tokens["Color.Accent"]).ShouldBeLessThan(3.0);

    [Theory]
    [InlineData("#000000", "#FFFFFF", 21.0)]
    [InlineData("#FFFFFF", "#FFFFFF", 1.0)]
    [InlineData("#2046C8", "#FFFFFF", 7.58)]
    [InlineData("#151A21", "#FFFFFF", 17.48)]
    [InlineData("#8C95A2", "#FFFFFF", 3.03)]
    public void Ratio_MatchesKnownValues(string foreground, string background, double expected)
    {
        ContrastMath.Ratio(foreground, background).ShouldBe(expected, 0.01);
        ContrastMath.Ratio(background, foreground).ShouldBe(expected, 0.01);
    }

    [Fact]
    public void ParseHex_AcceptsAlphaColors_AndRejectsGarbage()
    {
        ContrastMath.ParseHex("#66141A23").ShouldBe(((byte)0x14, (byte)0x1A, (byte)0x23));
        Should.Throw<Exception>(() => ContrastMath.ParseHex("#12345"));
    }

    [Fact]
    public void DisabledText_IsKnownToBeBelowTheTextThreshold_AndStaysExempt()
        => ContrastMath.Ratio(Tokens["Color.Text.Disabled"], Tokens["Color.Surface.Base"]).ShouldBeLessThan(4.5);
}
