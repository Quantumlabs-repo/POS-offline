using System.Windows;
using YourPOS.Presentation.Formatting;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Money input (DESIGN-SYSTEM §7.3): decimals default to the currency's minor units (set <see cref="MaxDecimals"/> for
/// e.g. the 4-decimal average cost); the currency symbol is a non-editable adornment at the PHYSICAL side given by the
/// store format (prefix = left of the digits, in both UI languages, §13.5), never typed or parsed; formatting uses
/// <see cref="MoneyFormatter"/> without the symbol. Template: Themes/Controls/MoneyBox.xaml.
/// </summary>
public sealed class MoneyBox : NumericBox
{
    public static readonly DependencyProperty MaxDecimalsProperty = DependencyProperty.Register(
        nameof(MaxDecimals), typeof(int?), typeof(MoneyBox), new FrameworkPropertyMetadata(null, OnMaxDecimalsChanged),
        value => value is null or >= 0 and <= 6);

    private static readonly DependencyPropertyKey SymbolTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(SymbolText), typeof(string), typeof(MoneyBox), new FrameworkPropertyMetadata(string.Empty));

    public static readonly DependencyProperty SymbolTextProperty = SymbolTextPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey IsSymbolPrefixPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsSymbolPrefix), typeof(bool), typeof(MoneyBox), new FrameworkPropertyMetadata(true));

    public static readonly DependencyProperty IsSymbolPrefixProperty = IsSymbolPrefixPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey HasSymbolPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasSymbol), typeof(bool), typeof(MoneyBox), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty HasSymbolProperty = HasSymbolPropertyKey.DependencyProperty;

    public MoneyBox() => UpdateSymbol();

    /// <summary>Null (default): the currency's minor units.</summary>
    public int? MaxDecimals
    {
        get => (int?)GetValue(MaxDecimalsProperty);
        set => SetValue(MaxDecimalsProperty, value);
    }

    public string SymbolText => (string)GetValue(SymbolTextProperty);

    public bool IsSymbolPrefix => (bool)GetValue(IsSymbolPrefixProperty);

    public bool HasSymbol => (bool)GetValue(HasSymbolProperty);

    protected override int EffectiveDecimals => MaxDecimals ?? EffectiveFormat.MinorUnits;

    protected override string FormatValue(decimal value)
        => MoneyFormatter.Format(value, EffectiveFormat, includeSymbol: false, decimals: EffectiveDecimals);

    protected override void OnFormatChanged()
    {
        UpdateSymbol();
        base.OnFormatChanged();
    }

    private static void OnMaxDecimalsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((MoneyBox)d).OnFormatChanged();

    private void UpdateSymbol()
    {
        var format = EffectiveFormat;
        var symbol = format.Symbol ?? string.Empty;
        SetValue(SymbolTextPropertyKey, symbol);
        SetValue(HasSymbolPropertyKey, symbol.Length > 0);
        SetValue(IsSymbolPrefixPropertyKey, format.SymbolPosition == CurrencySymbolPosition.Prefix);
    }
}
