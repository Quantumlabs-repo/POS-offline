using System.Text.RegularExpressions;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Localization;

/// <summary>
/// Quality gate: every resource key a Presentation ViewModel names by literal exists in both resource files, so a
/// shell screen never renders a "[Key]" marker. Keys built at run time are covered by their own gates (enums, error
/// codes, hardware notices, license reasons below).
/// </summary>
public sealed partial class PresentationKeysTests
{
    [Fact]
    public void LiteralKeys_InPresentation_ExistInBothLanguages()
    {
        var keys = RepositoryPaths.SourceFiles("src/YourPOS.Presentation", "*.cs")
            .SelectMany(path => LiteralKey().Matches(WithoutComments(File.ReadAllText(path))).Select(match => match.Groups[1].Value))
            .Where(key => !key.StartsWith("YourPOS.", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        keys.Count.ShouldBeGreaterThan(50);
        var pair = LocalizationResources.UiStrings;
        var english = pair.LoadNeutral();
        var arabic = pair.LoadArabic();
        var missing = keys.Where(key => !english.ContainsKey(key) && !HasPluralFamily(english, key)).Order(StringComparer.Ordinal)
            .Concat(keys.Where(key => !arabic.ContainsKey(key) && !HasPluralFamily(arabic, key)).Order(StringComparer.Ordinal).Select(key => "ar:" + key))
            .ToList();

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void EveryDatabaseHealthCheckKind_HasDisplayText_InBothLanguages()
    {
        var pair = LocalizationResources.UiStrings;
        foreach (var name in Enum.GetNames<YourPOS.Application.Abstractions.Persistence.DatabaseHealthCheckKind>())
        {
            pair.LoadNeutral().ShouldContainKey("Enum.DatabaseHealthCheckKind." + name);
            pair.LoadArabic().ShouldContainKey("Enum.DatabaseHealthCheckKind." + name);
        }
    }

    private static string WithoutComments(string source)
        => string.Join('\n', source.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static bool HasPluralFamily(IReadOnlyDictionary<string, string> table, string baseKey)
        => table.ContainsKey(baseKey + ".other");

    [GeneratedRegex(@"""([A-Z][A-Za-z0-9]*(?:\.[A-Za-z0-9]+)+)""")]
    private static partial Regex LiteralKey();
}
