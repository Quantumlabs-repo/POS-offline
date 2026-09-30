using System.Xml.Linq;

namespace YourPOS.Application.Tests.Localization;

/// <summary>
/// Quality gate 1 (ARCHITECTURE §11.6): finds literal user-facing text in XAML.
/// <list type="bullet">
/// <item>Text-bearing attributes: <c>Text</c>, <c>Content</c>, <c>Header</c>, <c>Title</c>, <c>ToolTip</c>,
/// <c>ToolTipService.ToolTip</c>, <c>AutomationProperties.Name</c>/<c>HelpText</c>/<c>ItemStatus</c>, and any
/// (attached) property whose name contains <c>Placeholder</c> or <c>Watermark</c>.</item>
/// <item>The same properties set through property elements (<c>&lt;TextBlock.Text&gt;</c>) or a <c>Setter</c>.</item>
/// <item>Direct text content of text elements (<c>TextBlock</c>, <c>Run</c>, <c>Button</c>, ...).</item>
/// </list>
/// A value is allowed when it is a markup extension (starts with <c>{</c> but not the <c>{}</c> literal escape) or when
/// it contains no letter or digit (glyph icons from the private-use area, separators such as "•" or "—").
/// Design-time (<c>d:</c>) attributes are ignored.
/// </summary>
internal static class XamlLiteralTextScanner
{
    private static readonly XNamespace DesignNamespace = "http://schemas.microsoft.com/expression/blend/2008";

    private static readonly HashSet<string> TextProperties = new(StringComparer.Ordinal)
    {
        "Text", "Content", "Header", "Title", "ToolTip", "ToolTipService.ToolTip",
        "AutomationProperties.Name", "AutomationProperties.HelpText", "AutomationProperties.ItemStatus",
    };

    private static readonly HashSet<string> TextElements = new(StringComparer.Ordinal)
    {
        "TextBlock", "Run", "Span", "Bold", "Italic", "Underline", "Hyperlink", "Paragraph", "Label", "Button",
        "ToggleButton", "RepeatButton", "CheckBox", "RadioButton", "TextBox", "MenuItem", "TabItem", "GroupBox",
        "Expander", "ToolTip", "Window", "ContentControl", "ComboBoxItem", "ListBoxItem", "HeaderedContentControl",
        "AccessText",
    };

    public static IReadOnlyList<string> FindLiterals(string xaml)
    {
        var findings = new List<string>();
        var document = XDocument.Parse(xaml, LoadOptions.SetLineInfo);

        foreach (var element in document.Descendants())
        {
            var line = ((System.Xml.IXmlLineInfo)element).LineNumber;

            foreach (var attribute in element.Attributes())
            {
                if (attribute.IsNamespaceDeclaration || attribute.Name.Namespace == DesignNamespace)
                {
                    continue;
                }

                if (IsTextProperty(attribute.Name.LocalName) && IsLiteral(attribute.Value))
                {
                    findings.Add($"line {line}: {element.Name.LocalName} {attribute.Name.LocalName}=\"{attribute.Value}\"");
                }
            }

            if (element.Name.LocalName == "Setter"
                && (string?)element.Attribute("Property") is { } property
                && IsTextProperty(property)
                && (string?)element.Attribute("Value") is { } setterValue
                && IsLiteral(setterValue))
            {
                findings.Add($"line {line}: Setter {property}=\"{setterValue}\"");
            }

            var directText = string.Concat(element.Nodes().OfType<XText>().Select(text => text.Value)).Trim();
            if (directText.Length > 0 && IsTextContainer(element.Name.LocalName) && IsLiteral(directText))
            {
                findings.Add($"line {line}: <{element.Name.LocalName}> text \"{directText}\"");
            }
        }

        return findings;
    }

    /// <summary>True when <paramref name="value"/> is literal user-facing text rather than a binding, resource or glyph.</summary>
    public static bool IsLiteral(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('{') && !trimmed.StartsWith("{}", StringComparison.Ordinal))
        {
            return false;
        }

        return trimmed.Any(char.IsLetterOrDigit);
    }

    private static bool IsTextProperty(string name)
    {
        var owner = name.Contains('.', StringComparison.Ordinal) ? name[..name.LastIndexOf('.')] : null;
        var property = owner is null ? name : name[(owner.Length + 1)..];

        return TextProperties.Contains(name)
               || (owner is not null && TextProperties.Contains(property))
               || property.Contains("Placeholder", StringComparison.Ordinal)
               || property.Contains("Watermark", StringComparison.Ordinal);
    }

    /// <summary>Text elements, and property elements such as TextBlock.Text or Button.Content.</summary>
    private static bool IsTextContainer(string elementName)
        => TextElements.Contains(elementName)
           || (elementName.Contains('.', StringComparison.Ordinal) && IsTextProperty(elementName));
}
