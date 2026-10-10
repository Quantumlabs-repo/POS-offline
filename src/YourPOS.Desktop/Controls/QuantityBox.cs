using System.Globalization;
using System.Windows;
using System.Windows.Input;
using YourPOS.Presentation.Formatting;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Quantity input (DESIGN-SYSTEM §7.3): integers by default (<see cref="MaxDecimals"/> 0), up to 3 decimals for
/// weighed products; Up/Down change the value by <see cref="Step"/> (1, or 0.1 for weights); never below zero unless
/// <see cref="NumericBox.AllowNegative"/>. Separators come from the store format (same as money); formatting uses
/// <see cref="QuantityFormatter"/>. No spinner arrows. Template: Themes/Controls/QuantityBox.xaml.
/// </summary>
public sealed class QuantityBox : NumericBox
{
    public static readonly DependencyProperty MaxDecimalsProperty = DependencyProperty.Register(
        nameof(MaxDecimals), typeof(int), typeof(QuantityBox), new FrameworkPropertyMetadata(0, OnMaxDecimalsChanged),
        value => value is >= 0 and <= 6);

    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
        nameof(Step), typeof(decimal), typeof(QuantityBox), new FrameworkPropertyMetadata(1m),
        value => value is decimal step && step > 0);

    public int MaxDecimals
    {
        get => (int)GetValue(MaxDecimalsProperty);
        set => SetValue(MaxDecimalsProperty, value);
    }

    public decimal Step
    {
        get => (decimal)GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    protected override int EffectiveDecimals => MaxDecimals;

    protected override string FormatValue(decimal value) => QuantityFormatter.Format(value, MaxDecimals, NumberFormat());

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (Commit())
            {
                var next = (Value ?? 0m) + (e.Key == Key.Up ? Step : -Step);
                if (next < 0m && !AllowNegative)
                {
                    next = 0m;
                }

                SetCurrentValue(ValueProperty, next);
                SelectAll();
            }

            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private static void OnMaxDecimalsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((QuantityBox)d).OnFormatChanged();

    // Quantities use the store's separators so "1,250.500" reads the same as money on this till.
    private NumberFormatInfo NumberFormat()
    {
        var format = EffectiveFormat;
        var numbers = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
        numbers.NumberDecimalSeparator = string.IsNullOrEmpty(format.DecimalSeparator) ? "." : format.DecimalSeparator;
        numbers.NumberGroupSeparator = format.GroupSeparator ?? string.Empty;
        return numbers;
    }
}
