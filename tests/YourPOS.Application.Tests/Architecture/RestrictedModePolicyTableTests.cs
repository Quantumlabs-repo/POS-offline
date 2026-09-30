using YourPOS.Application.Licensing;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// R9 and R1 (LICENSING.md §6.2, ARCHITECTURE §2.3): RestrictedModePolicy is exactly the documented table,
/// every command type is classified, and the override grant path stays open in Restricted/Invalid.
/// </summary>
public sealed class RestrictedModePolicyTableTests
{
    private const string GrantPathCommand = "RequestOverrideCommand";

    [Fact]
    public void LicensingDocument_PolicyTable_IsParsed()
    {
        LicensingPolicyDocument.ByCommand.Count.ShouldBeGreaterThan(50, "LICENSING.md §6.2 table parsing looks broken.");
        LicensingPolicyDocument.ByCommand.ShouldContainKey("CompleteSaleCommand");
        LicensingPolicyDocument.ByCommand.ShouldContainKey("LoginCommand");
    }

    [Fact]
    public void PolicyTable_Keys_EqualLicensingDocumentCommands()
    {
        var documented = LicensingPolicyDocument.ByCommand.Keys.ToHashSet(StringComparer.Ordinal);
        var table = RestrictedModePolicy.Table.Keys.ToHashSet(StringComparer.Ordinal);

        documented.Except(table).Order(StringComparer.Ordinal)
            .ShouldBeEmpty("Commands in LICENSING.md §6.2 that are missing from RestrictedModePolicy.");
        table.Except(documented).Order(StringComparer.Ordinal)
            .ShouldBeEmpty("Stale RestrictedModePolicy entries that are not in LICENSING.md §6.2.");
    }

    [Fact]
    public void PolicyTable_Classifications_MatchLicensingDocument()
    {
        var mismatches = LicensingPolicyDocument.ByCommand
            .Where(entry => RestrictedModePolicy.Table.ContainsKey(entry.Key))
            .Where(entry => RestrictedModePolicy.Table[entry.Key] != Expected(entry.Value))
            .Select(entry => $"{entry.Key}: code says {RestrictedModePolicy.Table[entry.Key]}, LICENSING.md line {entry.Value.LineNumber} says {Expected(entry.Value)}")
            .ToList();

        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public void EveryCommandType_IsClassifiedInPolicyTable()
    {
        var unclassified = TypeCollections.From(SourceAssemblies.UseCaseAssemblies)
            .Where(UseCaseContracts.IsCommand)
            .Where(type => !RestrictedModePolicy.Table.ContainsKey(type.Name))
            .Select(type => type.FullName)
            .ToList();

        unclassified.ShouldBeEmpty("Every command must appear in RestrictedModePolicy and LICENSING.md §6.2 (R9).");
    }

    [Fact]
    public void RequestOverrideCommand_IsAllowedInRestricted()
    {
        RestrictedModePolicy.Table.ShouldContainKey(GrantPathCommand);
        RestrictedModePolicy.Table[GrantPathCommand].ShouldBe(RestrictedModeClassification.AllowedInRestricted);
    }

    [Fact]
    public void AllowedCommandsNeedingStepUpOrOverride_HaveGrantPathAllowed()
    {
        var dependents = LicensingPolicyDocument.Rows
            .Where(row => row.IsAllowed && NeedsGrant(row.PermissionCell))
            .SelectMany(row => row.Commands)
            .ToList();

        dependents.ShouldNotBeEmpty("LICENSING.md §6.2 lists Allowed commands that need step-up or override (R1).");

        // The grant path is RequestOverrideCommand plus any dedicated step-up command the table may name later.
        var grantPath = LicensingPolicyDocument.ByCommand.Keys
            .Where(name => name.Contains("StepUp", StringComparison.Ordinal))
            .Append(GrantPathCommand)
            .Distinct(StringComparer.Ordinal);

        foreach (var command in grantPath)
        {
            RestrictedModePolicy.Table.TryGetValue(command, out var classification).ShouldBeTrue($"{command} is missing from the policy table.");
            classification.ShouldBe(
                RestrictedModeClassification.AllowedInRestricted,
                $"{command} must be Allowed because {string.Join(", ", dependents)} depend on it (R1).");
        }
    }

    private static bool NeedsGrant(string permissionCell)
        => permissionCell.Contains("step-up", StringComparison.OrdinalIgnoreCase)
           || permissionCell.Contains("override", StringComparison.OrdinalIgnoreCase);

    private static RestrictedModeClassification Expected(PolicyTableRow row)
        => row.IsAllowed ? RestrictedModeClassification.AllowedInRestricted : RestrictedModeClassification.BlockedInRestricted;
}
