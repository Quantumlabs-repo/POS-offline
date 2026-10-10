using YourPOS.Presentation.Formatting;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Static access point for the store's money format in XAML (the MoneyBox/QuantityBox styles bind
/// <c>{Binding Path=(c:DisplayFormatSource.Currency)}</c>). The composition root (WP3b) sets <see cref="Currency"/>
/// from <c>IDisplaySettings.Currency</c> and again whenever the settings change; until then
/// <see cref="CurrencyFormat.Neutral"/> applies (no hard-coded currency, P3-D7). Raises the WPF static-property change
/// event so bound controls update live.
/// </summary>
public static class DisplayFormatSource
{
    private static CurrencyFormat _currency = CurrencyFormat.Neutral;

    /// <summary>WPF's convention for change notification of a bindable static property named Currency.</summary>
    public static event EventHandler? CurrencyChanged;

    public static CurrencyFormat Currency
    {
        get => _currency;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Equals(_currency, value))
            {
                return;
            }

            _currency = value;
            CurrencyChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
