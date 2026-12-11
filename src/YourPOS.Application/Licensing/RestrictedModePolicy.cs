namespace YourPOS.Application.Licensing;

public enum RestrictedModeClassification
{
    AllowedInRestricted,
    BlockedInRestricted,
}

/// <summary>
/// The single place the Restricted/Invalid allow-list lives (ARCHITECTURE §9.3, LICENSING.md §6.2, R9).
/// Keyed by command type NAME so the table can list commands that later phases implement; the architecture
/// test checks that the key set equals LICENSING.md §6.2 and that every ICommand type in the assembly is classified.
/// Unclassified commands are blocked.
/// </summary>
public static partial class RestrictedModePolicy
{
    public static IReadOnlyDictionary<string, RestrictedModeClassification> Table => ClassificationTable;

    public static RestrictedModeClassification Classify(Type commandType)
    {
        ArgumentNullException.ThrowIfNull(commandType);
        return ClassificationTable.TryGetValue(commandType.Name, out var classification)
            ? classification
            : RestrictedModeClassification.BlockedInRestricted;
    }

    public static bool IsAllowedInRestricted(Type commandType)
        => Classify(commandType) == RestrictedModeClassification.AllowedInRestricted;

    /// <summary>
    /// True when the license gate (LicensePolicyBehavior) will refuse <paramref name="commandType"/> in
    /// <paramref name="snapshot"/>'s mode. AuthorizationBehavior uses it to keep an override/step-up grant unconsumed for
    /// a command that the gate is about to block (ROADMAP Phase 1 note).
    /// </summary>
    public static bool Blocks(Abstractions.Licensing.LicenseSnapshot snapshot, Type commandType)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.IsRestricted && !IsAllowedInRestricted(commandType);
    }
}
