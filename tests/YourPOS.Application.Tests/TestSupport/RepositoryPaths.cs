namespace YourPOS.Application.Tests.TestSupport;

/// <summary>Locates the repository root (the directory containing YourPOS.sln) from the test output directory.</summary>
internal static class RepositoryPaths
{
    private static readonly Lazy<string> LazyRoot = new(FindRoot);

    public static string Root => LazyRoot.Value;

    public static string Combine(params string[] segments) => Path.Combine([Root, .. segments]);

    /// <summary>Source files under <paramref name="relativeDirectory"/>, excluding bin/ and obj/ output.</summary>
    public static IReadOnlyList<string> SourceFiles(string relativeDirectory, string searchPattern)
    {
        var directory = Combine(relativeDirectory);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return Directory
            .EnumerateFiles(directory, searchPattern, SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(Path.GetRelativePath(directory, path)))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static bool IsBuildOutput(string relativePath)
    {
        var segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Any(segment => segment is "bin" or "obj");
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "YourPOS.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException(
            $"Could not find YourPOS.sln in any parent of '{AppContext.BaseDirectory}'. Run the tests from inside the repository.");
    }
}
