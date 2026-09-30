using System.Reflection;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Tests.Hardware;
using YourPOS.Application.Common;

namespace YourPOS.Application.Tests.Localization;

/// <summary>
/// Quality gate 3 (ARCHITECTURE §11.6): every cross-cutting error code and every displayed enum value has a
/// resource key in both languages. Feature phases extend <see cref="DisplayedEnums"/> and add their error classes.
/// </summary>
public sealed class ResourceCoverageTests
{
    /// <summary>Enums whose values are shown to users. Key format: <c>Enum.{EnumName}.{Member}</c>.</summary>
    private static readonly Type[] DisplayedEnums = [typeof(LicenseMode), typeof(LicenseReason), typeof(ErrorCategory)];

    [Fact]
    public void ErrorCodes_HaveResourceKeys_InBothLanguages()
    {
        var expected = typeof(ErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => "Error." + (string)field.GetRawConstantValue()!)
            .ToList();

        expected.ShouldNotBeEmpty();
        AssertKeysPresent(expected);
    }

    [Fact]
    public void DisplayedEnums_HaveResourceKeys_InBothLanguages()
        => AssertKeysPresent(DisplayedEnums
            .SelectMany(type => Enum.GetNames(type).Select(member => $"Enum.{type.Name}.{member}"))
            .ToList());

    /// <summary>
    /// U15: every (device, issue) the evaluator can produce for a device needing attention has a warning text
    /// (<c>Desktop/Shell/HardwareNotices</c>, key <c>Hardware.Notice.{Device}.{Issue}</c>).
    /// </summary>
    [Fact]
    public void HardwareNotices_HaveResourceKeys_InBothLanguages()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var input in HardwareStateEvaluatorTests.AllInputs())
        {
            var (printer, drawer) = HardwareStateEvaluator.Evaluate(input);
            if (printer.NeedsAttention)
            {
                keys.Add($"Hardware.Notice.{HardwareDevice.ReceiptPrinter}.{printer.Issue}");
            }

            if (drawer.NeedsAttention)
            {
                keys.Add($"Hardware.Notice.{HardwareDevice.CashDrawer}.{drawer.Issue}");
            }
        }

        keys.Count.ShouldBe(8);
        AssertKeysPresent([.. keys]);
    }

    private static void AssertKeysPresent(IReadOnlyList<string> expected)
    {
        var neutral = LocalizationResources.UiStrings.LoadNeutral();
        var arabic = LocalizationResources.UiStrings.LoadArabic();

        expected.Where(key => !neutral.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.resx.");
        expected.Where(key => !arabic.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.ar.resx.");
    }
}
