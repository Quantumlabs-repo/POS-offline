using YourPOS.Application.Abstractions.Settings;

namespace YourPOS.Presentation.Identity;

/// <summary>A currency the first-run wizard can pre-fill. Presets are convenience only: every field stays editable and nothing is market-specific in code (CLAUDE.md §26).</summary>
public sealed record CurrencyPreset(string Code, string Symbol, CurrencySymbolPosition Position, int MinorUnits, string Denominations)
{
    public static IReadOnlyList<CurrencyPreset> All { get; } =
    [
        new("USD", "$", CurrencySymbolPosition.Prefix, 2, "1, 5, 10, 20, 50, 100"),
        new("EUR", "€", CurrencySymbolPosition.Prefix, 2, "5, 10, 20, 50, 100"),
        new("LBP", "ل.ل.", CurrencySymbolPosition.Suffix, 0, "1000, 5000, 10000, 20000, 50000, 100000"),
    ];
}

/// <summary>The wizard steps (DEPLOYMENT.md §7 steps 2 and 3; the license step arrives with Phase 15).</summary>
public enum FirstRunStep
{
    Store,
    Currency,
    Owner,
    RecoveryCode,
}
