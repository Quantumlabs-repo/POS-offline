using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// Source scans of YourPOS.Desktop (net10.0-windows, not loadable on Linux). ARCHITECTURE §2.2, §2.3, §11.1, §11.2:
/// Infrastructure is touched only by the composition root, and Desktop never sees EF Core or a DbContext.
/// Comments are ignored.
/// </summary>
public sealed class DesktopSourceTests
{
    private const string DesktopDirectory = "src/YourPOS.Desktop";

    /// <summary>The only Desktop files allowed to use Infrastructure types (ARCHITECTURE §11.1).</summary>
    private static readonly string[] CompositionRootFiles = ["App.xaml.cs", "CompositionRoot.cs"];

    [Fact]
    public void DesktopSources_DoNotReference_EntityFrameworkCore()
        => FilesContaining("Microsoft.EntityFrameworkCore")
            .ShouldBeEmpty("Desktop must not use EF Core (ARCHITECTURE §2.3).");

    [Fact]
    public void DesktopSources_DoNotReference_DbContext()
        => FilesContaining("DbContext")
            .ShouldBeEmpty("Desktop never touches a DbContext (ARCHITECTURE §11.2).");

    [Fact]
    public void DesktopSources_UseInfrastructureNamespace_OnlyInCompositionRoot()
        => FilesContaining("YourPOS.Infrastructure")
            .Where(file => !IsCompositionRoot(file))
            .ShouldBeEmpty("Only App.xaml.cs and CompositionRoot.cs may use YourPOS.Infrastructure (ARCHITECTURE §11.1).");

    [Fact]
    public void DesktopSources_UseSystemOperationRunner_OnlyInCompositionRoot()
        => FilesContaining("SystemOperationRunner")
            .Where(file => !IsCompositionRoot(file))
            .ShouldBeEmpty("SystemPrincipal entry points are created only by the composition root (ARCHITECTURE §9.2, R5).");

    [Fact]
    public void DesktopSources_Exist()
        => RepositoryPaths.SourceFiles(DesktopDirectory, "*.cs").ShouldNotBeEmpty("The Desktop source scan found no files; the path is wrong.");

    private static bool IsCompositionRoot(string relativePath)
        => CompositionRootFiles.Contains(Path.GetFileName(relativePath), StringComparer.Ordinal);

    private static List<string> FilesContaining(string token)
    {
        var csharp = RepositoryPaths.SourceFiles(DesktopDirectory, "*.cs")
            .Select(path => (path, text: SourceText.StripCSharpComments(File.ReadAllText(path))));
        var xaml = RepositoryPaths.SourceFiles(DesktopDirectory, "*.xaml")
            .Select(path => (path, text: SourceText.StripXmlComments(File.ReadAllText(path))));

        return csharp.Concat(xaml)
            .Where(file => file.text.Contains(token, StringComparison.Ordinal))
            .Select(file => RepositoryPaths.Relative(file.path))
            .ToList();
    }
}
