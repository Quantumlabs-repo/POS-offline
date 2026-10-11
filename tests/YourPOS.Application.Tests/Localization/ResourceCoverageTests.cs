using System.Reflection;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Tests.Hardware;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Validation;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;
using YourPOS.Infrastructure.Errors;
using YourPOS.Presentation.Shell;

namespace YourPOS.Application.Tests.Localization;

/// <summary>
/// Quality gate 3 (ARCHITECTURE §11.6): every cross-cutting error code and every displayed enum value has a
/// resource key in both languages. Feature phases extend <see cref="DisplayedEnums"/> and add their error classes.
/// </summary>
public sealed class ResourceCoverageTests
{
    /// <summary>Enums whose values are shown to users. Key format: <c>Enum.{EnumName}.{Member}</c>.</summary>
    private static readonly Type[] DisplayedEnums =
    [
        typeof(LicenseMode), typeof(LicenseReason), typeof(ErrorCategory),
        typeof(SaleUnit), typeof(StockMovementType), typeof(StockAdjustmentKind),
    ];

    /// <summary>
    /// The SQLSTATE 55P03 (lock_not_available) code: required explicitly so the text exists even before or independently
    /// of the <see cref="PersistenceConflictCodes"/> constant (review B8; the translator maps it to Conflict).
    /// </summary>
    private const string LockTimeoutKey = "Error.Persistence.LockTimeout";

    [Fact]
    public void ErrorCodes_HaveResourceKeys_InBothLanguages()
    {
        var expected = ErrorKeysOf(typeof(ErrorCodes));

        expected.ShouldNotBeEmpty();
        AssertKeysPresent(expected);
    }

    /// <summary>
    /// Codes produced when PostgreSQL rejects a change (unique constraints, routines.sql triggers, lock timeout) reach
    /// the user through the same <c>Error.{Code}</c> lookup, so each needs both languages (review C2).
    /// </summary>
    [Fact]
    public void PersistenceConflictCodes_HaveResourceKeys_InBothLanguages()
    {
        var expected = ErrorKeysOf(typeof(PersistenceConflictCodes));

        expected.Count.ShouldBeGreaterThanOrEqualTo(14);
        AssertKeysPresent([.. expected.Append(LockTimeoutKey).Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Phase 5: every catalog, inventory and generic validation code reaches the user as <c>Error.{Code}</c>.</summary>
    [Fact]
    public void CatalogInventoryAndValidationCodes_HaveResourceKeys_InBothLanguages()
    {
        var expected = new[] { typeof(CatalogErrors), typeof(InventoryErrors), typeof(ValidationCodes) }
            .SelectMany(ErrorKeysOf)
            .ToList();

        expected.Count.ShouldBeGreaterThanOrEqualTo(30);
        AssertKeysPresent(expected);
    }

    [Fact]
    public void DisplayedEnums_HaveResourceKeys_InBothLanguages()
        => AssertKeysPresent(DisplayedEnums
            .SelectMany(type => Enum.GetNames(type).Select(member => $"Enum.{type.Name}.{member}"))
            .ToList());

    /// <summary>
    /// U15: every (device, issue) the evaluator can produce for a device needing attention has a warning text
    /// (<c>Presentation/Shell/HardwareNotices</c>, key <c>Hardware.Notice.{Device}.{Issue}</c>).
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
                keys.Add(HardwareNotices.KeyFor(HardwareDevice.ReceiptPrinter, printer.Issue));
            }

            if (drawer.NeedsAttention)
            {
                keys.Add(HardwareNotices.KeyFor(HardwareDevice.CashDrawer, drawer.Issue));
            }
        }

        keys.Count.ShouldBe(8);
        AssertKeysPresent([.. keys]);
    }

    private static List<string> ErrorKeysOf(Type codes)
        => codes
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => "Error." + (string)field.GetRawConstantValue()!)
            .ToList();

    private static void AssertKeysPresent(IReadOnlyList<string> expected)
    {
        var neutral = LocalizationResources.UiStrings.LoadNeutral();
        var arabic = LocalizationResources.UiStrings.LoadArabic();

        expected.Where(key => !neutral.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.resx.");
        expected.Where(key => !arabic.ContainsKey(key)).ShouldBeEmpty("Missing from Strings.ar.resx.");
    }
}
