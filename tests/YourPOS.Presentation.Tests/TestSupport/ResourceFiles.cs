using System.Xml.Linq;

namespace YourPOS.Presentation.Tests.TestSupport;

/// <summary>Reads the Desktop neutral resource file from the repository (for tests that keep code and copy in step).</summary>
internal static class ResourceFiles
{
    public static IReadOnlyDictionary<string, string> English() => Load("Strings.resx");

    public static IReadOnlyDictionary<string, string> Arabic() => Load("Strings.ar.resx");

    private static Dictionary<string, string> Load(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "YourPOS.sln")))
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("Repository root (YourPOS.sln) not found above the test binaries.");
        var path = Path.Combine(directory.FullName, "src", "YourPOS.Desktop", "Resources", file);
        return XDocument.Load(path).Root!.Elements("data")
            .Where(data => data.Attribute("type") is null && data.Attribute("mimetype") is null)
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty, StringComparer.Ordinal);
    }
}
