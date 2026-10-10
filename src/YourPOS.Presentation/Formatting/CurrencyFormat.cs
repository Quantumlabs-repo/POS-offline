namespace YourPOS.Presentation.Formatting;

/// <summary>
/// The store's money format, from the <c>currency</c> setting (DATABASE §11, DESIGN-SYSTEM §13.14). Used by
/// <see cref="MoneyFormatter"/> and <see cref="NumericInputParser"/>; money never uses <c>CurrentCulture</c> (P3-D7).
/// Nothing hard-codes a currency: until the settings load, <see cref="Neutral"/> (no symbol) applies.
/// </summary>
/// <param name="Code">ISO-style code for reference (<c>LBP</c>, <c>USD</c>); not displayed by the formatter.</param>
/// <param name="Symbol">Displayed symbol (<c>$</c>, <c>ل.ل.</c>); may be empty.</param>
/// <param name="SymbolPosition">Physical symbol position.</param>
/// <param name="MinorUnits">Decimal places of the currency (0–3 in V1 settings).</param>
/// <param name="DecimalSeparator">Decimal separator (non-empty).</param>
/// <param name="GroupSeparator">Thousands separator; empty means no grouping.</param>
public sealed record CurrencyFormat(
    string Code,
    string Symbol,
    CurrencySymbolPosition SymbolPosition,
    int MinorUnits,
    string DecimalSeparator,
    string GroupSeparator)
{
    /// <summary>The placeholder format before store settings load: no symbol, 2 minor units, "1,234.50".</summary>
    public static CurrencyFormat Neutral { get; } = new(string.Empty, string.Empty, CurrencySymbolPosition.Prefix, 2, ".", ",");
}
