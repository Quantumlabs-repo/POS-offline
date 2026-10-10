using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Localization;

/// <summary>Quality gate 2 (ARCHITECTURE §11.6): en/ar key parity both ways, no empty values, identical placeholders.</summary>
public sealed class ResourceParityTests
{
    public static TheoryData<string> Pairs => new(LocalizationResources.AllPairs().Select(pair => pair.Label));

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ResourcePair_Keys_MatchInBothDirections(string label)
    {
        var pair = Find(label);
        var neutral = pair.LoadNeutral();
        var arabic = pair.LoadArabic();

        neutral.Keys.Except(arabic.Keys).Order(StringComparer.Ordinal).ShouldBeEmpty($"Keys in {label} missing from the Arabic file.");

        // Arabic plural families have four more categories than English (zero, two, few, many): those keys exist only in
        // the Arabic file and are covered by the plural-family gate (PluralFamilyTests).
        arabic.Keys.Except(neutral.Keys).Where(key => !PluralKeys.IsArabicOnlyCategory(key)).Order(StringComparer.Ordinal)
            .ShouldBeEmpty($"Keys in the Arabic file of {label} missing from the neutral file.");
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ResourcePair_Values_AreNotEmpty(string label)
    {
        var pair = Find(label);
        var empty = pair.LoadNeutral().Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => "en:" + entry.Key)
            .Concat(pair.LoadArabic().Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => "ar:" + entry.Key))
            .ToList();

        empty.ShouldBeEmpty($"Empty resource values in {label}.");
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ResourcePair_Placeholders_MatchPerKey(string label)
    {
        var pair = Find(label);
        var arabic = pair.LoadArabic();
        var mismatches = pair.LoadNeutral()
            .Where(entry => arabic.ContainsKey(entry.Key))
            .Where(entry => !PlaceholdersFor(entry.Key, entry.Value).SetEquals(PlaceholdersFor(entry.Key, arabic[entry.Key])))
            .Select(entry => $"{entry.Key}: en '{entry.Value}' vs ar '{arabic[entry.Key]}'")
            .ToList();

        mismatches.ShouldBeEmpty($"Format placeholders differ in {label}.");
    }

    [Fact]
    public void Placeholders_ParsesCompositeFormatItems()
    {
        ResxFile.Placeholders("{0} of {1:N2} ({2,-5}) {{3}}").ShouldBe(["0", "1", "2"], ignoreOrder: true);
        ResxFile.Placeholders("Expires {date:d MMMM yyyy}, {count} days {{literal}}").ShouldBe(["date", "count"], ignoreOrder: true);
        ResxFile.Placeholders("No arguments").ShouldBeEmpty();
    }

    /// <summary>
    /// Placeholder names of one value. In a plural family (<c>.one</c>, <c>.other</c>...) the <c>count</c> placeholder is
    /// optional: Arabic "ثانية واحدة" / "ثانيتين" state the number in words (DESIGN-SYSTEM §13.10).
    /// </summary>
    private static IReadOnlySet<string> PlaceholdersFor(string key, string value)
    {
        var names = ResxFile.Placeholders(value);
        return PluralKeys.IsCategoryKey(key) ? names.Where(name => name != "count").ToHashSet(StringComparer.Ordinal) : names;
    }

    private static ResourcePair Find(string label) => LocalizationResources.AllPairs().Single(pair => pair.Label == label);
}

/// <summary>Recognizes the plural-category suffixes of resource keys (<c>Key.one</c> ... <c>Key.other</c>).</summary>
internal static class PluralKeys
{
    private static readonly string[] Categories = ["zero", "one", "two", "few", "many", "other"];

    public static bool IsCategoryKey(string key) => Categories.Any(category => key.EndsWith("." + category, StringComparison.Ordinal));

    public static bool IsArabicOnlyCategory(string key)
        => new[] { "zero", "two", "few", "many" }.Any(category => key.EndsWith("." + category, StringComparison.Ordinal));

    /// <summary>The key without its category suffix.</summary>
    public static string BaseOf(string key) => key[..key.LastIndexOf('.')];
}

/// <summary>
/// Plural-family completeness (DESIGN-SYSTEM §13.10): English defines exactly {one, other} for a family and Arabic all six
/// categories, for every family that has any category key.
/// </summary>
public sealed class PluralFamilyTests
{
    private static readonly string[] English = ["one", "other"];
    private static readonly string[] Arabic = ["zero", "one", "two", "few", "many", "other"];

    [Fact]
    public void EveryPluralFamily_IsComplete_InBothLanguages()
    {
        var pair = LocalizationResources.UiStrings;
        var problems = Problems(pair.LoadNeutral().Keys, pair.LoadArabic().Keys);

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void PluralFamilyCheck_ReportsAMissingAndAnExtraCategory()
    {
        string[] english = ["Items.one", "Items.other", "Lone.one", "Odd.one", "Odd.other", "Odd.few"];
        string[] arabic = ["Items.zero", "Items.one", "Items.two", "Items.few", "Items.many", "Items.other", "Lone.zero", "Odd.zero", "Odd.one", "Odd.two", "Odd.few", "Odd.many", "Odd.other"];

        var problems = Problems(english, arabic);

        problems.ShouldContain(problem => problem.StartsWith("en Lone", StringComparison.Ordinal));
        problems.ShouldContain(problem => problem.StartsWith("ar Lone", StringComparison.Ordinal));
        problems.ShouldContain(problem => problem.StartsWith("en Odd", StringComparison.Ordinal));
        problems.ShouldNotContain(problem => problem.Contains("Items", StringComparison.Ordinal));
    }

    private static List<string> Problems(IEnumerable<string> englishKeys, IEnumerable<string> arabicKeys)
    {
        var problems = new List<string>();
        Check("en", englishKeys, English, problems);
        Check("ar", arabicKeys, Arabic, problems);
        return problems;
    }

    private static void Check(string language, IEnumerable<string> keys, string[] required, List<string> problems)
    {
        foreach (var family in keys.Where(PluralKeys.IsCategoryKey).GroupBy(PluralKeys.BaseOf, StringComparer.Ordinal))
        {
            var present = family.Select(key => key[(key.LastIndexOf('.') + 1)..]).ToHashSet(StringComparer.Ordinal);
            if (!present.SetEquals(required))
            {
                problems.Add($"{language} {family.Key}: has [{string.Join(", ", present.Order())}], needs exactly [{string.Join(", ", required)}]");
            }
        }
    }
}
