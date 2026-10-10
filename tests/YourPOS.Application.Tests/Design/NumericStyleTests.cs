using System.Xml.Linq;

namespace YourPOS.Application.Tests.Design;

/// <summary>DESIGN-SYSTEM §3.4 / §13.6: money, quantities and codes use tabular figures and are pinned left-to-right.</summary>
public sealed class NumericStyleTests
{
    private static readonly XNamespace Xaml = ThemeDictionary.Xaml;

    /// <summary>Styles by key (or by <c>implicit:TargetType</c>), across every theme dictionary.</summary>
    private static readonly IReadOnlyDictionary<string, XElement> Styles = LoadStyles();

    public static TheoryData<string> NumericStyles => new(
        "Type.Numeric.Base", "Type.Money.Medium", "Type.Money.Large", "Type.Money.Total", "Type.Code",
        "Grid.Cell.Numeric", "Grid.Cell.Numeric.Strong", "Grid.Cell.Numeric.Large",
        "implicit:c:MoneyBox", "implicit:c:QuantityBox", "MoneyBox.Large", "QuantityBox.Large",
        "TextBox.Code", "TextBox.Code.Large", "TextBox.Scan");

    public static TheoryData<string> LeftToRightStyles => new(
        "Type.Numeric.Base", "Type.Money.Medium", "Type.Money.Large", "Type.Money.Total", "Type.Code",
        "Grid.Cell.Numeric", "Grid.Cell.Numeric.Strong", "Grid.Cell.Numeric.Large",
        "implicit:c:MoneyBox", "implicit:c:QuantityBox", "MoneyBox.Large", "QuantityBox.Large",
        "DataGrid.Cell.Numeric", "DataGrid.Cell.Numeric.Dense", "DataGrid.Header.Numeric", "DataGrid.Header.Dense.Numeric");

    [Theory]
    [MemberData(nameof(NumericStyles))]
    public void NumericStyle_UsesTabularFigures(string style)
        => EffectiveSetter(style, "Typography.NumeralAlignment").ShouldBe("Tabular");

    [Theory]
    [MemberData(nameof(LeftToRightStyles))]
    public void NumericStyle_IsPinnedLeftToRight(string style)
        => EffectiveSetter(style, "FlowDirection").ShouldBe("LeftToRight");

    [Fact]
    public void MoneyStyles_NeverInheritTheTextAlignmentOfProse()
        => EffectiveSetter("Type.Money.Total", "TextAlignment").ShouldBe("Right");

    [Fact]
    public void EffectiveSetter_FollowsBasedOnAndPrefersTheDerivedStyle()
    {
        var styles = Parse("""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Style x:Key="A" TargetType="TextBlock"><Setter Property="P" Value="base"/><Setter Property="Q" Value="q"/></Style>
              <Style x:Key="B" TargetType="TextBlock" BasedOn="{StaticResource A}"><Setter Property="P" Value="derived"/></Style>
            </ResourceDictionary>
            """);

        Resolve(styles, "B", "P").ShouldBe("derived");
        Resolve(styles, "B", "Q").ShouldBe("q");
        Resolve(styles, "A", "Missing").ShouldBeNull();
    }

    private static string? EffectiveSetter(string style, string property)
    {
        Styles.ShouldContainKey(style);
        return Resolve(Styles, style, property);
    }

    private static string? Resolve(IReadOnlyDictionary<string, XElement> styles, string key, string property)
    {
        for (var current = styles[key]; current is not null;)
        {
            var setter = current.Elements().FirstOrDefault(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == property);
            if (setter is not null)
            {
                return (string?)setter.Attribute("Value");
            }

            var basedOn = (string?)current.Attribute("BasedOn");
            if (basedOn is null)
            {
                return null;
            }

            var baseKey = basedOn.Trim().Replace("{StaticResource", string.Empty, StringComparison.Ordinal).Trim();
            baseKey = baseKey.EndsWith("}}", StringComparison.Ordinal) ? baseKey[..^1] : baseKey.TrimEnd('}');
            baseKey = baseKey.Trim();
            if (baseKey.StartsWith("{x:Type ", StringComparison.Ordinal))
            {
                baseKey = "implicit:" + baseKey["{x:Type ".Length..].TrimEnd('}').Trim();
            }

            current = styles.GetValueOrDefault(baseKey);
        }

        return null;
    }

    private static Dictionary<string, XElement> LoadStyles()
    {
        var all = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(ThemeDictionary.ThemesDirectory, "*.xaml", SearchOption.AllDirectories))
        {
            foreach (var pair in Parse(File.ReadAllText(path)))
            {
                all.TryAdd(pair.Key, pair.Value);
            }
        }

        return all;
    }

    private static Dictionary<string, XElement> Parse(string xaml)
    {
        var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var style in XDocument.Parse(xaml).Root!.Elements().Where(e => e.Name.LocalName == "Style"))
        {
            var key = (string?)style.Attribute(Xaml + "Key") ?? "implicit:" + (string?)style.Attribute("TargetType");
            result.TryAdd(key, style);
        }

        return result;
    }
}
