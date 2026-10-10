using System.Text.RegularExpressions;
using System.Xml.Linq;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Design;

/// <summary>The design-system dictionaries under <c>Themes/</c>, parsed once for the integrity gates.</summary>
internal static partial class ThemeDictionary
{
    public static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static string ThemesDirectory { get; } = RepositoryPaths.Combine("src", "YourPOS.Desktop", "Themes");

    public static string ThemeEntry { get; } = Path.Combine(ThemesDirectory, "Theme.xaml");

    /// <summary>Top-level keys of one dictionary file (children of the root with an <c>x:Key</c>), plus implicit style target types.</summary>
    public static IReadOnlyList<string> TopLevelKeys(string path) => TopLevelKeysOf(XDocument.Load(path, LoadOptions.SetLineInfo));

    public static IReadOnlyList<string> TopLevelKeysOf(XDocument document)
        => document.Root!.Elements()
            .Where(element => !element.Name.LocalName.EndsWith(".MergedDictionaries", StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute(Xaml + "Key"))
            .Where(key => key is not null)
            .Select(key => key!)
            .ToList();

    /// <summary>Every <c>x:Key</c> anywhere in the document (local resources inside templates and styles included).</summary>
    public static IReadOnlySet<string> AllKeys(XDocument document)
        => document.Descendants().Select(element => (string?)element.Attribute(Xaml + "Key")).Where(key => key is not null).Select(key => key!).ToHashSet(StringComparer.Ordinal);

    /// <summary>The <c>Source</c> files merged by <paramref name="path"/>, in order, resolved against its directory.</summary>
    public static IReadOnlyList<string> MergedSources(string path)
        => XDocument.Load(path, LoadOptions.SetLineInfo).Descendants()
            .Where(element => element.Name.LocalName == "ResourceDictionary" && element.Attribute("Source") is not null)
            .Select(element => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, (string)element.Attribute("Source")!)))
            .ToList();

    /// <summary>Resource keys referenced by <c>{StaticResource}</c> / <c>{DynamicResource}</c> in the document's attributes.</summary>
    public static IReadOnlyList<(string Kind, string Key, int Line)> References(XDocument document)
    {
        var references = new List<(string, string, int)>();
        foreach (var element in document.Descendants())
        {
            var line = ((System.Xml.IXmlLineInfo)element).LineNumber;
            foreach (var attribute in element.Attributes())
            {
                foreach (Match match in Reference().Matches(attribute.Value))
                {
                    var key = match.Groups[2].Value.StartsWith("ResourceKey=", StringComparison.Ordinal) ? match.Groups[2].Value["ResourceKey=".Length..] : match.Groups[2].Value;
                    if (!key.StartsWith('{'))
                    {
                        references.Add((match.Groups[1].Value, key, line));
                    }
                }
            }
        }

        return references;
    }

    [GeneratedRegex(@"\{(StaticResource|DynamicResource)\s+([^\s}]+)\s*\}")]
    private static partial Regex Reference();
}
