using System.Text.RegularExpressions;

namespace YourPOS.Application.Tests.TestSupport;

internal static partial class SourceText
{
    /// <summary>
    /// Removes C# comments (line, block and XML doc) so source scans do not trip on prose. Heuristic: string literals
    /// are not special-cased, so text after a "//" inside a literal (for example a URL) is ignored by the scan.
    /// </summary>
    public static string StripCSharpComments(string source)
        => LineComment().Replace(BlockComment().Replace(source, " "), string.Empty);

    /// <summary>Removes XML comments from XAML.</summary>
    public static string StripXmlComments(string source) => XmlComment().Replace(source, " ");

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XmlComment();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockComment();

    [GeneratedRegex(@"//[^\r\n]*")]
    private static partial Regex LineComment();
}
