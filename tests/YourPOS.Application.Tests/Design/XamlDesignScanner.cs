using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace YourPOS.Application.Tests.Design;

/// <summary>
/// Static design-token lint over XAML (DESIGN-SYSTEM §14.3 rules 1, 2, 5, 6; §3.2). View files (outside <c>Themes/</c>)
/// must not carry visual literals: they use the theme's styles and tokens. A finding is suppressed for an element by an
/// XML comment immediately before it: <c>&lt;!-- design-exception: reason --&gt;</c>.
/// </summary>
internal static partial class XamlDesignScanner
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace Design = "http://schemas.microsoft.com/expression/blend/2008";

    private static readonly HashSet<string> BrushProperties = new(StringComparer.Ordinal)
    {
        "Background", "Foreground", "BorderBrush", "Fill", "Stroke", "OpacityMask", "Color", "CaretBrush", "SelectionBrush",
    };

    private static readonly HashSet<string> TypographyProperties = new(StringComparer.Ordinal)
    {
        "FontSize", "FontWeight", "FontFamily", "FontStyle", "FontStretch", "LineHeight",
    };

    private static readonly HashSet<string> ThicknessProperties = new(StringComparer.Ordinal)
    {
        "Margin", "Padding", "BorderThickness", "StrokeThickness",
    };

    private static readonly HashSet<string> HeightProperties = new(StringComparer.Ordinal) { "Height", "MinHeight", "MaxHeight" };

    private static readonly HashSet<string> GridDefinitions = new(StringComparer.Ordinal) { "RowDefinition", "ColumnDefinition" };

    /// <summary>Rules for a view file: literals that belong in the theme.</summary>
    public static IReadOnlyList<string> FindViewViolations(string xaml)
    {
        var findings = new List<string>();
        foreach (var (element, line) in Elements(xaml))
        {
            if (IsExempt(element))
            {
                continue;
            }

            var name = element.Name.LocalName;
            if (name is "Style" or "ControlTemplate")
            {
                findings.Add($"line {line}: <{name}> declared in a view (use a theme style, DESIGN-SYSTEM §14.3 rule 1)");
            }

            foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace != Design && a.Name.Namespace != Xaml))
            {
                var property = attribute.Name.LocalName;
                var value = attribute.Value.Trim();
                if (IsMarkup(value))
                {
                    continue;
                }

                if (HexColor().IsMatch(value))
                {
                    findings.Add($"line {line}: {name} {property}=\"{value}\" color literal (use a Brush.* token)");
                }
                else if (BrushProperties.Contains(property) && !value.Equals("Transparent", StringComparison.Ordinal) && value.Length > 0)
                {
                    findings.Add($"line {line}: {name} {property}=\"{value}\" named color (use a Brush.* token)");
                }
                else if (TypographyProperties.Contains(property))
                {
                    findings.Add($"line {line}: {name} {property}=\"{value}\" typography literal (use a Type.* style)");
                }
                else if (ThicknessProperties.Contains(property) && !IsAllZero(value))
                {
                    findings.Add($"line {line}: {name} {property}=\"{value}\" spacing literal (use a Thickness.*/Space.* token)");
                }
                else if (property == "CornerRadius" && !IsAllZero(value))
                {
                    findings.Add($"line {line}: {name} CornerRadius=\"{value}\" (use a CornerRadius.* token)");
                }
                else if (HeightProperties.Contains(property) && !GridDefinitions.Contains(name) && !IsFlexible(value))
                {
                    findings.Add($"line {line}: {name} {property}=\"{value}\" fixed height (use a Size.* token or a style)");
                }
                else if (property == "FlowDirection")
                {
                    findings.Add($"line {line}: {name} FlowDirection=\"{value}\" (direction comes from LocalizationRoot / numeric styles, §13.4)");
                }
            }
        }

        return findings;
    }

    /// <summary>Rules for every XAML file, themes included: typographic habits the design system bans (§3.2).</summary>
    public static IReadOnlyList<string> FindGlobalViolations(string xaml)
    {
        var findings = new List<string>();
        foreach (var (element, line) in Elements(xaml))
        {
            if (IsExempt(element))
            {
                continue;
            }

            foreach (var attribute in element.Attributes())
            {
                if (attribute.Name.LocalName is "FontStyle" && attribute.Value.Equals("Italic", StringComparison.Ordinal))
                {
                    findings.Add($"line {line}: FontStyle=Italic is banned (Arabic has no italic; use weight or color)");
                }

                if (attribute.Name.LocalName == "TextAlignment" && attribute.Value.Equals("Justify", StringComparison.Ordinal))
                {
                    findings.Add($"line {line}: TextAlignment=Justify is banned");
                }

                if (attribute.Name.LocalName.Contains("CharacterSpacing", StringComparison.Ordinal))
                {
                    findings.Add($"line {line}: letter/character spacing is banned (breaks Arabic joining)");
                }
            }

            if (element.Name.LocalName == "Setter"
                && ((string?)element.Attribute("Property") ?? string.Empty) is var property)
            {
                var value = (string?)element.Attribute("Value") ?? string.Empty;
                if (property == "FontStyle" && value == "Italic")
                {
                    findings.Add($"line {line}: Setter FontStyle=Italic is banned");
                }

                if (property == "TextAlignment" && value == "Justify")
                {
                    findings.Add($"line {line}: Setter TextAlignment=Justify is banned");
                }

                if (property.Contains("CharacterSpacing", StringComparison.Ordinal))
                {
                    findings.Add($"line {line}: Setter {property} is banned");
                }
            }
        }

        return findings;
    }

    /// <summary>
    /// Shadow hosts (§4.5, §14.4): an <c>Effect</c> on an element that has text-bearing content disables ClearType, so an
    /// effect may only sit on an EMPTY host (no text-bearing descendants), or in a style whose key names a shadow.
    /// </summary>
    public static IReadOnlyList<string> FindEffectViolations(string xaml)
    {
        var findings = new List<string>();
        var textBearing = new HashSet<string>(StringComparer.Ordinal)
        {
            "TextBlock", "ContentPresenter", "TextBox", "Label", "AccessText", "Run", "ItemsPresenter", "ScrollContentPresenter",
            "ContentControl", "Button", "ScrollViewer", "ItemsControl", "ListBox", "DataGrid", "ComboBox", "TextBoxView",
        };

        foreach (var (element, line) in Elements(xaml))
        {
            if (IsExempt(element))
            {
                continue;
            }

            if (element.Name.LocalName == "Setter" && (string?)element.Attribute("Property") == "Effect")
            {
                var style = element.Ancestors().FirstOrDefault(a => a.Name.LocalName == "Style");
                var key = (string?)style?.Attribute(Xaml + "Key") ?? string.Empty;
                if (!key.Contains("Shadow", StringComparison.Ordinal))
                {
                    findings.Add($"line {line}: Effect set by style '{key}' which is not a shadow-host style");
                }

                continue;
            }

            var hasEffect = element.Attribute("Effect") is not null
                || element.Elements().Any(child => child.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal));
            if (!hasEffect)
            {
                continue;
            }

            var bearing = element.Descendants().Where(d => !d.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal))
                .Where(d => textBearing.Contains(d.Name.LocalName))
                .Select(d => d.Name.LocalName)
                .FirstOrDefault();
            if (bearing is not null)
            {
                findings.Add($"line {line}: {element.Name.LocalName} has an Effect and contains <{bearing}> (use an empty shadow-host element)");
            }
        }

        return findings;
    }

    private static IEnumerable<(XElement Element, int Line)> Elements(string xaml)
    {
        var document = XDocument.Parse(xaml, LoadOptions.SetLineInfo);
        return document.Descendants().Select(element => (element, ((IXmlLineInfo)element).LineNumber));
    }

    private static bool IsExempt(XElement element)
        => element.PreviousNode is XComment comment
           && comment.Value.TrimStart().StartsWith("design-exception:", StringComparison.Ordinal);

    private static bool IsMarkup(string value) => value.StartsWith('{') && !value.StartsWith("{}", StringComparison.Ordinal);

    private static bool IsAllZero(string value)
        => value.Split(',', ' ').Where(part => part.Length > 0).All(part => double.TryParse(part, out var number) && number == 0);

    private static bool IsFlexible(string value) => value is "Auto" or "NaN" || value.Contains('*', StringComparison.Ordinal);

    [GeneratedRegex("^#(?:[0-9A-Fa-f]{3,4}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColor();
}
