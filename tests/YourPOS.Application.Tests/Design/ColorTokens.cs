using System.Xml.Linq;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Design;

/// <summary>The <c>Color.*</c> tokens of <c>Themes/Tokens/Colors.xaml</c> (hex strings, #RRGGBB or #AARRGGBB).</summary>
internal static class ColorTokens
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static IReadOnlyDictionary<string, string> Load()
        => Parse(File.ReadAllText(RepositoryPaths.Combine("src", "YourPOS.Desktop", "Themes", "Tokens", "Colors.xaml")));

    public static IReadOnlyDictionary<string, string> Parse(string xaml)
        => XDocument.Parse(xaml).Root!.Elements()
            .Where(element => element.Name.LocalName == "Color" && element.Attribute(Xaml + "Key") is not null)
            .ToDictionary(element => (string)element.Attribute(Xaml + "Key")!, element => element.Value.Trim(), StringComparer.Ordinal);
}
