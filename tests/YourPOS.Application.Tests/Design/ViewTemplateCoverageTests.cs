using System.Text.RegularExpressions;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Design;

/// <summary>
/// Every Presentation ViewModel the window renders by type has an implicit <c>DataTemplate</c> in Desktop XAML
/// (ARCHITECTURE §11.2): dialogs, startup gates, the shell regions and every registered navigation destination. A missing
/// template would show the class name instead of a screen, and only on Windows, so this runs the check from source on Linux.
/// </summary>
public sealed partial class ViewTemplateCoverageTests
{
    /// <summary>ViewModels that are NOT drawn through an implicit DataTemplate, with the reason.</summary>
    private static readonly Dictionary<string, string> NotTemplated = new(StringComparer.Ordinal)
    {
        ["MainWindowViewModel"] = "the DataContext of MainWindow itself",
        ["DialogHostViewModel"] = "the DataContext of DialogHostView itself",
        ["NavigationRailViewModel"] = "its Items are bound to the rail ListBox in ShellView",
        ["NavigationItemViewModel"] = "rail items use the ListBox ItemTemplate in ShellView",
        ["PromptDialogViewModel"] = "covered as a DialogViewModel below",
    };

    [Fact]
    public void RenderedViewModels_HaveAnImplicitDataTemplate()
    {
        var templated = TemplatedTypeNames(DesktopXaml());
        var required = RenderedViewModelNames();

        required.ShouldContain("ShellViewModel");
        required.ShouldContain("ConfirmDialogViewModel");
        required.ShouldContain("UnexpectedErrorDialogViewModel");
        required.ShouldNotContain("DialogViewModel");
        required.Except(templated).Order(StringComparer.Ordinal).ShouldBeEmpty("ViewModels drawn by type need `<DataTemplate DataType=\"{x:Type ...}\">` in Desktop XAML.");
    }

    [Fact]
    public void RegisteredNavigationDestinations_HaveAnImplicitDataTemplate()
    {
        var registered = RepositoryPaths.SourceFiles("src", "*.cs")
            .SelectMany(path => Destination().Matches(File.ReadAllText(path)).Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        registered.ShouldContain("ComponentGalleryViewModel");
        registered.Except(TemplatedTypeNames(DesktopXaml())).ShouldBeEmpty("A page registered with AddNavigationDestination needs its view template.");
    }

    [Fact]
    public void TheExclusionList_OnlyNamesRealViewModels()
    {
        var all = PresentationClasses().Select(declaration => declaration.Name).ToHashSet(StringComparer.Ordinal);

        NotTemplated.Keys.Except(all).ShouldBeEmpty();
    }

    [Fact]
    public void ClassScan_ReadsNamesBasesAndAbstractness()
    {
        var found = ClassDeclaration().Matches("public abstract partial class DialogViewModel : ObservableObject\npublic sealed partial class Foo(int x) : DialogViewModel<bool>\npublic sealed class Bare\n");

        found.Select(match => match.Groups[2].Value).ShouldBe(["DialogViewModel", "Foo", "Bare"]);
        found[0].Groups[1].Value.ShouldContain("abstract");
        found[1].Groups[3].Value.ShouldContain("DialogViewModel<bool>");
    }

    [Fact]
    public void TemplateScan_FindsDataTypeDeclarations()
    {
        var names = TemplatedTypeNames(["<DataTemplate DataType=\"{x:Type vm:Foo}\"/><DataTemplate DataType=\"{x:Type Bar}\"/><x:Type Baz/>"]);

        names.ShouldBe(["Foo", "Bar"], ignoreOrder: true);
    }

    private static IReadOnlySet<string> RenderedViewModelNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, bases, path, isAbstract) in PresentationClasses())
        {
            if (isAbstract)
            {
                continue;
            }

            var isDialog = bases.Contains("DialogViewModel", StringComparison.Ordinal);
            var isGate = bases.Contains("GateViewModel", StringComparison.Ordinal);
            var isShellRegion = name.EndsWith("ViewModel", StringComparison.Ordinal)
                && (path.Contains("/Shell/", StringComparison.Ordinal) || path.Contains("/Startup/", StringComparison.Ordinal) || path.Contains("/Gallery/", StringComparison.Ordinal));
            if (isDialog || isGate || (isShellRegion && !NotTemplated.ContainsKey(name)))
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static List<(string Name, string Bases, string Path, bool IsAbstract)> PresentationClasses()
        => [.. RepositoryPaths.SourceFiles("src/YourPOS.Presentation", "*.cs")
            .SelectMany(path => ClassDeclaration().Matches(File.ReadAllText(path))
                .Select(match => (match.Groups[2].Value, match.Groups[3].Value, RepositoryPaths.Relative(path), match.Groups[1].Value.Contains("abstract", StringComparison.Ordinal))))];

    private static IReadOnlyList<string> DesktopXaml() => [.. RepositoryPaths.SourceFiles("src/YourPOS.Desktop", "*.xaml").Select(File.ReadAllText)];

    private static IReadOnlySet<string> TemplatedTypeNames(IEnumerable<string> xamlTexts)
        => xamlTexts.SelectMany(text => DataType().Matches(text).Select(match => match.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"DataType=""\{x:Type\s+(?:\w+:)?(\w+)\}""")]
    private static partial Regex DataType();

    [GeneratedRegex(@"^\s*((?:public|internal)\s+(?:abstract\s+|sealed\s+|static\s+|partial\s+)*)class\s+(\w+)(?:\([^)]*\))?\s*(?::\s*([^\r\n{]+))?", RegexOptions.Multiline)]
    private static partial Regex ClassDeclaration();

    [GeneratedRegex(@"AddNavigationDestination<(?!TViewModel)(\w+)>")]
    private static partial Regex Destination();
}
