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
        arabic.Keys.Except(neutral.Keys).Order(StringComparer.Ordinal).ShouldBeEmpty($"Keys in the Arabic file of {label} missing from the neutral file.");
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
            .Where(entry => !ResxFile.Placeholders(entry.Value).SetEquals(ResxFile.Placeholders(arabic[entry.Key])))
            .Select(entry => $"{entry.Key}: en '{entry.Value}' vs ar '{arabic[entry.Key]}'")
            .ToList();

        mismatches.ShouldBeEmpty($"Format placeholders differ in {label}.");
    }

    [Fact]
    public void Placeholders_ParsesCompositeFormatItems()
    {
        ResxFile.Placeholders("{0} of {1:N2} ({2,-5}) {{3}}").ShouldBe([0, 1, 2], ignoreOrder: true);
        ResxFile.Placeholders("No arguments").ShouldBeEmpty();
    }

    private static ResourcePair Find(string label) => LocalizationResources.AllPairs().Single(pair => pair.Label == label);
}
