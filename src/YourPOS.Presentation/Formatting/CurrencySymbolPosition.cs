namespace YourPOS.Presentation.Formatting;

/// <summary>
/// Physical position of the currency symbol (DESIGN-SYSTEM §13.5): <see cref="Prefix"/> = left of the digits,
/// <see cref="Suffix"/> = right of the digits, identical in the English and Arabic UI.
/// </summary>
public enum CurrencySymbolPosition
{
    Prefix,
    Suffix,
}
