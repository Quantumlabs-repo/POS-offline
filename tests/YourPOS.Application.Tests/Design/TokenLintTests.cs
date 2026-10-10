using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Design;

/// <summary>DESIGN-SYSTEM §12.3 / §14.3 token lint: views use the theme; nothing bans-by-design slips in.</summary>
public sealed class TokenLintTests
{
    private const string Presentation = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    private static IReadOnlyList<string> DesktopXaml() => RepositoryPaths.SourceFiles("src/YourPOS.Desktop", "*.xaml");

    private static bool IsTheme(string path) => RepositoryPaths.Relative(path).Contains("/Themes/", StringComparison.Ordinal);

    [Fact]
    public void Views_CarryNoVisualLiterals()
    {
        var views = DesktopXaml().Where(path => !IsTheme(path) && !Path.GetFileName(path).Equals("App.xaml", StringComparison.Ordinal)).ToList();
        views.ShouldNotBeEmpty();

        var findings = views.SelectMany(path => XamlDesignScanner.FindViewViolations(File.ReadAllText(path)).Select(f => $"{RepositoryPaths.Relative(path)} {f}")).ToList();

        findings.ShouldBeEmpty("Views reference theme styles and tokens; see DESIGN-SYSTEM §14.3. Use `<!-- design-exception: reason -->` only with a reason.");
    }

    [Fact]
    public void AllXaml_AvoidBannedTypographyHabits()
    {
        var findings = DesktopXaml().SelectMany(path => XamlDesignScanner.FindGlobalViolations(File.ReadAllText(path)).Select(f => $"{RepositoryPaths.Relative(path)} {f}")).ToList();

        findings.ShouldBeEmpty();
    }

    [Fact]
    public void Themes_PutEffectsOnlyOnEmptyShadowHosts()
    {
        var themes = DesktopXaml().Where(IsTheme).ToList();
        themes.ShouldNotBeEmpty();

        var findings = themes.SelectMany(path => XamlDesignScanner.FindEffectViolations(File.ReadAllText(path)).Select(f => $"{RepositoryPaths.Relative(path)} {f}")).ToList();

        findings.ShouldBeEmpty("An Effect on an element with text disables ClearType; use a separate empty shadow host (§4.5, §14.4).");
    }

    [Theory]
    [InlineData("<Border Background=\"#FFFFFF\"/>")]
    [InlineData("<Border Background=\"#80FFFFFF\"/>")]
    [InlineData("<TextBlock Foreground=\"Red\"/>")]
    [InlineData("<TextBlock FontSize=\"14\"/>")]
    [InlineData("<TextBlock FontWeight=\"Bold\"/>")]
    [InlineData("<TextBlock FontFamily=\"Segoe UI\"/>")]
    [InlineData("<Grid Margin=\"8\"/>")]
    [InlineData("<Grid Padding=\"4,2\"/>")]
    [InlineData("<Border BorderThickness=\"1\"/>")]
    [InlineData("<Border CornerRadius=\"6\"/>")]
    [InlineData("<Button Height=\"40\"/>")]
    [InlineData("<Button MinHeight=\"32\"/>")]
    [InlineData("<Grid FlowDirection=\"RightToLeft\"/>")]
    [InlineData("<Grid><Grid.Resources><Style TargetType=\"Button\"/></Grid.Resources></Grid>")]
    [InlineData("<Grid><Grid.Resources><ControlTemplate x:Key=\"T\" TargetType=\"Button\"/></Grid.Resources></Grid>")]
    public void ViewLint_Violation_IsReported(string element)
        => XamlDesignScanner.FindViewViolations(Wrap(element)).ShouldNotBeEmpty();

    [Theory]
    [InlineData("<Border Background=\"{StaticResource Brush.Surface.Base}\"/>")]
    [InlineData("<Border Background=\"Transparent\"/>")]
    [InlineData("<TextBlock Style=\"{StaticResource Type.Body}\"/>")]
    [InlineData("<Grid Margin=\"{StaticResource Thickness.Pad.Page}\"/>")]
    [InlineData("<Grid Margin=\"0\"/>")]
    [InlineData("<Border CornerRadius=\"0,0,0,0\"/>")]
    [InlineData("<Border Height=\"Auto\"/>")]
    [InlineData("<Grid><Grid.RowDefinitions><RowDefinition Height=\"48\"/><RowDefinition Height=\"*\"/></Grid.RowDefinitions></Grid>")]
    [InlineData("<Grid><Grid.ColumnDefinitions><ColumnDefinition MinHeight=\"10\" Width=\"200\"/></Grid.ColumnDefinitions></Grid>")]
    [InlineData("<DataTemplate DataType=\"{x:Type Grid}\"><Grid/></DataTemplate>")]
    [InlineData("<!-- design-exception: fixed LTR code field --><Grid FlowDirection=\"LeftToRight\"/>")]
    [InlineData("<Grid d:Margin=\"8\" xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\"/>")]
    public void ViewLint_ThemeUseAndExceptions_AreAllowed(string element)
        => XamlDesignScanner.FindViewViolations(Wrap(element)).ShouldBeEmpty();

    [Fact]
    public void ViewLint_ExceptionComment_OnlyCoversTheNextElement()
        => XamlDesignScanner.FindViewViolations(Wrap("<!-- design-exception: why --><Grid FlowDirection=\"LeftToRight\"/><Grid FlowDirection=\"LeftToRight\"/>")).Count.ShouldBe(1);

    [Theory]
    [InlineData("<TextBlock FontStyle=\"Italic\"/>")]
    [InlineData("<TextBlock TextAlignment=\"Justify\"/>")]
    [InlineData("<Style TargetType=\"TextBlock\"><Setter Property=\"FontStyle\" Value=\"Italic\"/></Style>")]
    [InlineData("<Style TargetType=\"TextBlock\"><Setter Property=\"TextAlignment\" Value=\"Justify\"/></Style>")]
    [InlineData("<TextBlock CharacterSpacing=\"20\"/>")]
    public void GlobalLint_BannedHabit_IsReported(string element)
        => XamlDesignScanner.FindGlobalViolations(Wrap(element)).ShouldNotBeEmpty();

    [Fact]
    public void GlobalLint_NormalStyle_IsAllowed()
        => XamlDesignScanner.FindGlobalViolations(Wrap("<TextBlock FontWeight=\"SemiBold\" TextAlignment=\"Right\"/>")).ShouldBeEmpty();

    [Fact]
    public void EffectLint_ShadowOnATextHost_IsReported_AndAnEmptyHostIsNot()
    {
        XamlDesignScanner.FindEffectViolations(Wrap("<Border Effect=\"{StaticResource Elevation.Popup}\"><TextBlock/></Border>")).ShouldNotBeEmpty();
        XamlDesignScanner.FindEffectViolations(Wrap("<Border><Border.Effect><DropShadowEffect/></Border.Effect><ContentPresenter/></Border>")).ShouldNotBeEmpty();
        XamlDesignScanner.FindEffectViolations(Wrap("<Border Effect=\"{StaticResource Elevation.Popup}\"/>")).ShouldBeEmpty();
        XamlDesignScanner.FindEffectViolations(Wrap("<Style x:Key=\"Dialog.Shadow\" TargetType=\"Border\"><Setter Property=\"Effect\" Value=\"{StaticResource E}\"/></Style>")).ShouldBeEmpty();
        XamlDesignScanner.FindEffectViolations(Wrap("<Style x:Key=\"Dialog.Chrome\" TargetType=\"Border\"><Setter Property=\"Effect\" Value=\"{StaticResource E}\"/></Style>")).ShouldNotBeEmpty();
    }

    private static string Wrap(string element) => $"<Grid {Presentation}>{element}</Grid>";
}
