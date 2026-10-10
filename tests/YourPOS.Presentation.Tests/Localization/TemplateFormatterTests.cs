using System.Globalization;
using YourPOS.Application.Common;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Localization;

public sealed class TemplateFormatterTests
{
    private static readonly CultureInfo English = FormattingCultureFactory.Create("en");
    private static readonly CultureInfo Arabic = FormattingCultureFactory.Create("ar");

    [Fact]
    public void Format_NamedPlaceholders_AreReplaced()
        => Fill("Added {product} by {user}", Named(("product", "Milk"), ("user", "Rana"))).ShouldBe("Added Milk by Rana");

    [Fact]
    public void Format_PositionalPlaceholders_AreReplaced()
        => TemplateFormatter.Format("{1} then {0}", null, ["a", "b"], English, isolateLtrRuns: false, Key)
            .ShouldBe("b then a");

    [Fact]
    public void Format_FormatSpecifier_UsesFormattingCulture()
        => Fill("{qty:0.000} kg", Named(("qty", 1.25m))).ShouldBe("1.250 kg");

    [Fact]
    public void Format_EscapedBraces_AreLiteral()
        => Fill("{{literal}} {name}", Named(("name", "x"))).ShouldBe("{literal} x");

    [Fact]
    public void Format_NoPlaceholders_ReturnsTemplate()
        => Fill("Plain text", null).ShouldBe("Plain text");

    [Fact]
    public void Format_MissingPlaceholder_StaysVisible_AndIsReported()
    {
        var missing = new List<string>();

        TemplateFormatter.Format("Hello {name}", null, null, English, false, Key, missing.Add).ShouldBe("Hello {name}");

        missing.ShouldBe(["name"]);
    }

    [Fact]
    public void Format_UnclosedBrace_IsLiteral() => Fill("Broken {name", Named(("name", "x"))).ShouldBe("Broken {name");

    [Fact]
    public void Format_EnumArgument_IsLocalizedThroughEnumKey()
        => Fill("Category: {c}", Named(("c", ErrorCategory.Conflict))).ShouldBe("Category: <Enum.ErrorCategory.Conflict>");

    [Fact]
    public void Format_NestedLocalizedText_UsesFormatNested_WhenGiven()
        => TemplateFormatter.Format(
                "Status: {s}", Named(("s", LocalizedText.Of("Shell.Ready"))), null, English, false, Key, null, text => "N:" + text.Key)
            .ShouldBe("Status: N:Shell.Ready");

    [Fact]
    public void Format_LtrTextAndNumbers_AreIsolated_OnlyInRightToLeft()
    {
        var args = Named(("receipt", new LtrText("S-000123")), ("total", -2m));
        const string Template = "{receipt}: {total}";

        TemplateFormatter.Format(Template, args, null, English, isolateLtrRuns: false, Key).ShouldBe("S-000123: -2");
        TemplateFormatter.Format(Template, args, null, Arabic, isolateLtrRuns: true, Key)
            .ShouldBe("⁦S-000123⁩: ⁦-2⁩");
    }

    [Fact]
    public void Format_PlainStringArgument_IsNotIsolated_InRightToLeft()
        => TemplateFormatter.Format("{p}", Named(("p", "حليب")), null, Arabic, true, Key).ShouldBe("حليب");

    [Fact]
    public void Format_UnderArabic_UsesWesternDigitsAndGregorianDates()
    {
        var date = new DateTime(2026, 1, 15, 14, 5, 0, DateTimeKind.Unspecified);

        var text = TemplateFormatter.Format(
            "{n:N2} {d:d MMMM yyyy}", Named(("n", 1234.5m), ("d", date)), null, Arabic, isolateLtrRuns: false, Key);

        text.ShouldBe("1,234.50 15 كانون الثاني 2026");
    }

    private static string Fill(string template, IReadOnlyDictionary<string, object>? named)
        => TemplateFormatter.Format(template, named, null, English, isolateLtrRuns: false, Key);

    private static string Key(string key) => "<" + key + ">";

    private static Dictionary<string, object> Named(params (string Name, object Value)[] pairs)
        => pairs.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
}
