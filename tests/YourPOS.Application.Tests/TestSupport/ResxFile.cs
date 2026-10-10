using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace YourPOS.Application.Tests.TestSupport;

/// <summary>Reads the string entries of a .resx file (entries with a <c>type</c> or <c>mimetype</c> are not strings).</summary>
internal static partial class ResxFile
{
    public static IReadOnlyDictionary<string, string> LoadStrings(string path)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var data in XDocument.Load(path).Root!.Elements("data"))
        {
            if (data.Attribute("type") is not null || data.Attribute("mimetype") is not null)
            {
                continue;
            }

            var name = (string?)data.Attribute("name")
                ?? throw new InvalidOperationException($"{path}: <data> element without a name.");
            if (!entries.TryAdd(name, (string?)data.Element("value") ?? string.Empty))
            {
                throw new InvalidOperationException($"{path}: duplicate resource key '{name}'.");
            }
        }

        return entries;
    }

    /// <summary>
    /// The placeholder names in <paramref name="value"/>: named ({date}, {quantity:0.###}) and positional ({0}, {1:N2}, {2,-5}) alike,
    /// without their format or alignment; escaped braces are ignored.
    /// </summary>
    public static IReadOnlySet<string> Placeholders(string value)
        => Placeholder().Matches(value.Replace("{{", string.Empty, StringComparison.Ordinal).Replace("}}", string.Empty, StringComparison.Ordinal))
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)(?:,\s*-?\d+)?(?::[^{}]*)?\}")]
    private static partial Regex Placeholder();
}
