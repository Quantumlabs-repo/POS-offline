using YourPOS.Application.Authorization;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Settings;

/// <summary>
/// The non-sensitive store display settings the shell needs BEFORE sign-in (P3-D4): store name, default UI language and
/// the money display format (DATABASE.md §11 <c>store</c> and <c>currency</c> sections). Anonymous and read-only; it
/// exposes nothing but what is printed on every receipt. Missing or malformed sections fall back to neutral defaults
/// (never an exception); the handler lives in Infrastructure because it reads <c>application_settings</c>.
/// </summary>
[AllowAnonymous]
public sealed record GetDisplaySettingsQuery : IQuery<DisplaySettingsDto>;

/// <summary>Where the currency symbol is drawn relative to the digits (physical, DESIGN-SYSTEM §13.5).</summary>
public enum CurrencySymbolPlacement
{
    Prefix,
    Suffix,
}

/// <summary>The store money display format (the <c>currency</c> section, without the cash denominations).</summary>
public sealed record CurrencyDisplayDto(
    string Code,
    string Symbol,
    CurrencySymbolPlacement SymbolPlacement,
    int MinorUnits,
    string DecimalSeparator,
    string GroupSeparator)
{
    /// <summary>The documented neutral defaults used for a missing or invalid section.</summary>
    public static CurrencyDisplayDto Neutral { get; } = new(string.Empty, string.Empty, CurrencySymbolPlacement.Prefix, 2, ".", ",");
}

/// <summary>Store name, default UI language (<c>en</c> | <c>ar</c>) and money format.</summary>
public sealed record DisplaySettingsDto(string StoreName, string DefaultUiLanguage, CurrencyDisplayDto Currency)
{
    public const string DefaultLanguage = "en";

    public static DisplaySettingsDto Neutral { get; } = new(string.Empty, DefaultLanguage, CurrencyDisplayDto.Neutral);
}
