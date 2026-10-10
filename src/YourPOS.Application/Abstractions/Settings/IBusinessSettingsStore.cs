namespace YourPOS.Application.Abstractions.Settings;

/// <summary>
/// The <c>store</c> business-settings section (DATABASE.md §11). <see cref="DefaultUiLanguage"/> (<c>en</c>|<c>ar</c>, U1)
/// is the UI language before login and for users without a preferred language. <see cref="TimeZone"/> is an IANA id.
/// </summary>
public sealed record StoreSettings(string Name, string Address, string Phone, string TimeZone, string DefaultUiLanguage);

/// <summary>Where the currency symbol is written (<c>prefix</c>|<c>suffix</c>).</summary>
public enum CurrencySymbolPosition
{
    Prefix,
    Suffix,
}

/// <summary>
/// The <c>currency</c> business-settings section (DATABASE.md §11): configuration only, nothing market-specific is
/// hard-coded (CLAUDE.md §26). <see cref="CashDenominations"/> null keeps the stored quick-tender list.
/// </summary>
public sealed record CurrencySettings(
    string Code,
    string Symbol,
    CurrencySymbolPosition SymbolPosition,
    int MinorUnits,
    string DecimalSeparator,
    string GroupSeparator,
    IReadOnlyList<decimal>? CashDenominations = null);

/// <summary>The <c>security</c> business-settings section (SECURITY.md §6.2): idle auto-lock, 1–60 minutes.</summary>
public sealed record SecuritySettings(int IdleLockMinutes);

/// <summary>
/// What the first-run wizard stores together with the Owner (DEPLOYMENT.md §7 steps 2–3, DATABASE.md §10):
/// the store section, the currency section and the receipt language (<c>en</c>|<c>ar</c>).
/// </summary>
public sealed record InitialBusinessSetup(StoreSettings Store, CurrencySettings Currency, string ReceiptLanguage);

/// <summary>
/// Narrow access to the DB business settings needed by Identity (Phase 4): the store default language and name, the idle
/// lock timeout, and the first-run write. Phase 16 (Settings) generalizes it. Reads fall back to the seeded defaults
/// when a section is missing or a field is absent; they never fail because of a malformed value (logged instead).
/// </summary>
public interface IBusinessSettingsStore
{
    Task<StoreSettings> GetStoreAsync(CancellationToken ct);

    Task<SecuritySettings> GetSecurityAsync(CancellationToken ct);

    /// <summary>
    /// Stages the first-run values: replaces the <c>store</c> section, replaces the <c>currency</c> section (keeping the
    /// stored cash denominations when none are given) and sets <c>receipt.language</c> (other receipt fields kept);
    /// <c>updated_by_user_id</c> = <paramref name="updatedByUserId"/>. Persisted by the command's SaveChanges.
    /// </summary>
    Task StageInitialSetupAsync(InitialBusinessSetup setup, Guid updatedByUserId, DateTimeOffset now, CancellationToken ct);
}
