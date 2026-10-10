using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// Source scans of YourPOS.Presentation (ARCHITECTURE §2.2, §11.2, ML-1). The assembly-reference tests catch a WPF
/// reference; these catch WPF namespaces or <c>MessageBox</c> appearing in source (for example through a type-forwarded
/// or reflection-based shortcut) before anyone adds the reference. Comments are ignored.
/// </summary>
public sealed class PresentationSourceTests
{
    private const string PresentationDirectory = "src/YourPOS.Presentation";

    [Fact]
    public void PresentationSources_DoNotUse_SystemWindows()
        => FilesContaining(SourceFiles(), "System.Windows")
            .ShouldBeEmpty("Presentation is WPF-free: views and WPF adapters live in YourPOS.Desktop (ARCHITECTURE §2.2).");

    [Fact]
    public void PresentationSources_DoNotUse_MessageBox()
        => FilesContaining(SourceFiles(), "MessageBox")
            .ShouldBeEmpty("No MessageBox in ViewModels; dialogs go through IDialogService (ARCHITECTURE §11.1).");

    [Fact]
    public void PresentationSources_DoNotUse_InfrastructureOrDbContext()
    {
        var files = SourceFiles();

        FilesContaining(files, "YourPOS.Infrastructure").ShouldBeEmpty("Presentation never uses Infrastructure (ARCHITECTURE §11.2).");
        FilesContaining(files, "DbContext").ShouldBeEmpty("Presentation never touches a DbContext (ARCHITECTURE §11.2).");
    }

    [Fact]
    public void PresentationSources_Exist()
        => SourceFiles().ShouldNotBeEmpty("The Presentation source scan found no files; the path is wrong.");

    [Fact]
    public void FilesContaining_IgnoresComments_AndFindsCode()
    {
        (string Path, string Text)[] files =
        [
            ("Commented.cs", SourceText.StripCSharpComments("// using System.Windows;\n/* MessageBox.Show() */ class A { }")),
            ("Code.cs", SourceText.StripCSharpComments("using System.Windows.Media; class B { }")),
        ];

        FilesContaining(files, "System.Windows").ShouldBe(["Code.cs"]);
        FilesContaining(files, "MessageBox").ShouldBeEmpty();
    }

    private static List<(string Path, string Text)> SourceFiles()
        => RepositoryPaths.SourceFiles(PresentationDirectory, "*.cs")
            .Select(path => (RepositoryPaths.Relative(path), SourceText.StripCSharpComments(File.ReadAllText(path))))
            .ToList();

    private static List<string> FilesContaining(IEnumerable<(string Path, string Text)> files, string token)
        => files.Where(file => file.Text.Contains(token, StringComparison.Ordinal)).Select(file => file.Path).ToList();
}
