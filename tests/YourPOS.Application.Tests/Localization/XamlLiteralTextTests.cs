using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Localization;

/// <summary>Quality gate 1 (ARCHITECTURE §11.6): no literal user-facing text in any Desktop XAML file.</summary>
public sealed class XamlLiteralTextTests
{
    private const string Presentation = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\"";

    [Fact]
    public void DesktopXaml_ContainsNoLiteralUserFacingText()
    {
        var files = RepositoryPaths.SourceFiles("src/YourPOS.Desktop", "*.xaml");
        files.ShouldNotBeEmpty("No XAML files found under src/YourPOS.Desktop; the scan path is wrong.");

        var findings = files
            .SelectMany(path => XamlLiteralTextScanner.FindLiterals(File.ReadAllText(path))
                .Select(finding => $"{RepositoryPaths.Relative(path)} {finding}"))
            .ToList();

        findings.ShouldBeEmpty("Use {loc:Tr Key} (or a binding) for user-facing text; see ARCHITECTURE §11.6.");
    }

    [Theory]
    [InlineData("<TextBlock Text=\"Hello\"/>")]
    [InlineData("<Window Title=\"MainWindow\"/>")]
    [InlineData("<Button Content=\"Pay\"/>")]
    [InlineData("<Button ToolTip=\"Pay now\"/>")]
    [InlineData("<Button ToolTipService.ToolTip=\"Pay now\"/>")]
    [InlineData("<Button AutomationProperties.Name=\"Pay\"/>")]
    [InlineData("<TextBox Watermark=\"Search\"/>")]
    [InlineData("<TextBox xmlns:ui=\"clr-namespace:X\" ui:Hint.PlaceholderText=\"Search\"/>")]
    [InlineData("<TextBlock Text=\"{}{0} items\"/>")]
    [InlineData("<TextBlock>Hello</TextBlock>")]
    [InlineData("<Button>Pay</Button>")]
    [InlineData("<TextBlock><Run>Total</Run></TextBlock>")]
    [InlineData("<TextBlock><TextBlock.Text>Hello</TextBlock.Text></TextBlock>")]
    [InlineData("<Style TargetType=\"Button\"><Setter Property=\"Content\" Value=\"Pay\"/></Style>")]
    [InlineData("<DataGridTextColumn Header=\"Price\"/>")]
    public void FindLiterals_LiteralText_IsReported(string element)
        => XamlLiteralTextScanner.FindLiterals(Wrap(element)).ShouldNotBeEmpty();

    [Theory]
    [InlineData("<TextBlock Text=\"{loc:Tr Checkout.Pay}\" xmlns:loc=\"clr-namespace:X\"/>")]
    [InlineData("<TextBlock Text=\"{Binding Total}\"/>")]
    [InlineData("<Window Title=\"{Binding Title}\"/>")]
    [InlineData("<TextBlock Text=\"&#xE710;\"/>")]
    [InlineData("<TextBlock Text=\" • \"/>")]
    [InlineData("<TextBlock d:Text=\"Design sample\"/>")]
    [InlineData("<Grid Grid.Row=\"1\" x:Name=\"Root\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"/>")]
    [InlineData("<SolidColorBrush>#FF000000</SolidColorBrush>")]
    [InlineData("<Button Content=\"{StaticResource PayIcon}\"/>")]
    public void FindLiterals_BindingsGlyphsAndNonText_AreAllowed(string element)
        => XamlLiteralTextScanner.FindLiterals(Wrap(element)).ShouldBeEmpty();

    private static string Wrap(string element) => $"<Grid {Presentation}>{element}</Grid>";
}
