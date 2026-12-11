using System.Reflection;
using YourPOS.Application.Identity;

namespace YourPOS.Application.Tests.Localization;

/// <summary>
/// Quality gate 3 (ARCHITECTURE §11.6) for Phase 4: every Identity error/field code has an <c>Error.{Code}</c> key and
/// every Identity audit event type an <c>Audit.{EventType}</c> key, in both languages.
/// </summary>
public sealed class IdentityResourceCoverageTests
{
    [Fact]
    public void IdentityErrorCodes_HaveResourceKeys_InBothLanguages()
    {
        var keys = typeof(IdentityErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => "Error." + (string)field.GetRawConstantValue()!)
            .ToList();

        keys.Count.ShouldBeGreaterThanOrEqualTo(30);
        AssertKeysPresent(keys);
    }

    [Fact]
    public void IdentityAuditEvents_HaveResourceKeys_InBothLanguages()
    {
        var constants = typeof(IdentityAuditEvents)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string) && ((string)field.GetRawConstantValue()!).Contains('.', StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        constants.ShouldBe(IdentityAuditEvents.All, ignoreOrder: true);
        AssertKeysPresent([.. IdentityAuditEvents.All.Select(eventType => "Audit." + eventType)]);
    }

    private static void AssertKeysPresent(IReadOnlyList<string> expected)
    {
        var neutral = LocalizationResources.UiStrings.LoadNeutral();
        var arabic = LocalizationResources.UiStrings.LoadArabic();

        expected.Where(key => !neutral.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.resx.");
        expected.Where(key => !arabic.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.ar.resx.");
    }
}
