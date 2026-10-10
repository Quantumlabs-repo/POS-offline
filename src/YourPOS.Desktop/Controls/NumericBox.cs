using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using YourPOS.Presentation.Formatting;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Shared editing behavior of <see cref="MoneyBox"/> and <see cref="QuantityBox"/> (DESIGN-SYSTEM §7.3, §13.5, §13.6):
/// the editing area is LTR and physically right-aligned (set by the styles); select-all on focus (keyboard and mouse);
/// typed characters filtered by <see cref="NumericInputParser.IsAllowedCharacter"/>; commit on focus loss or Enter
/// through <see cref="NumericInputParser.TryParse(string, int, CurrencyFormat, bool, out decimal, out NumericInputError)"/>;
/// on success the text is re-formatted (group separators, fixed decimals, no symbol inside the text); on failure the
/// text is KEPT, <see cref="InputError"/> is set and, when <see cref="Value"/> is bound, the binding is marked invalid
/// (Validation.HasError, so the error template shows). The value is never rounded. No parsing or formatting logic
/// lives here: it is all in YourPOS.Presentation.Formatting.
/// </summary>
public abstract class NumericBox : TextBox
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(decimal?), typeof(NumericBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged)
        {
            DefaultUpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
        });

    public static readonly DependencyProperty AllowNegativeProperty = DependencyProperty.Register(
        nameof(AllowNegative), typeof(bool), typeof(NumericBox), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty CurrencyFormatProperty = DependencyProperty.Register(
        nameof(CurrencyFormat), typeof(CurrencyFormat), typeof(NumericBox),
        new FrameworkPropertyMetadata(null, OnFormatInputChanged));

    private static readonly DependencyPropertyKey InputErrorPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(InputError), typeof(NumericInputError), typeof(NumericBox),
        new FrameworkPropertyMetadata(NumericInputError.None, OnInputErrorChanged));

    /// <summary>Why the last commit failed (None when the text is valid or empty).</summary>
    public static readonly DependencyProperty InputErrorProperty = InputErrorPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey HasInputErrorPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasInputError), typeof(bool), typeof(NumericBox), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty HasInputErrorProperty = HasInputErrorPropertyKey.DependencyProperty;

    private static readonly ValidationRule InputErrorRule = new NumericInputRule();

    private bool _updatingText;

    protected NumericBox()
    {
        DataObject.AddPastingHandler(this, OnPasting);
    }

    public decimal? Value
    {
        get => (decimal?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool AllowNegative
    {
        get => (bool)GetValue(AllowNegativeProperty);
        set => SetValue(AllowNegativeProperty, value);
    }

    /// <summary>Separators (and, for money, symbol and minor units). Null falls back to <see cref="DisplayFormatSource.Currency"/>.</summary>
    public CurrencyFormat? CurrencyFormat
    {
        get => (CurrencyFormat?)GetValue(CurrencyFormatProperty);
        set => SetValue(CurrencyFormatProperty, value);
    }

    public NumericInputError InputError => (NumericInputError)GetValue(InputErrorProperty);

    public bool HasInputError => (bool)GetValue(HasInputErrorProperty);

    /// <summary>The format in effect: <see cref="CurrencyFormat"/>, else the store format.</summary>
    protected CurrencyFormat EffectiveFormat => CurrencyFormat ?? DisplayFormatSource.Currency;

    /// <summary>Maximum significant decimals accepted (and shown) for the current settings.</summary>
    protected abstract int EffectiveDecimals { get; }

    /// <summary>Display text for a committed value (no currency symbol).</summary>
    protected abstract string FormatValue(decimal value);

    /// <summary>Commits the current text now (also called on focus loss and Enter). Returns false on an input error.</summary>
    public bool Commit()
    {
        var text = Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetInputError(NumericInputError.None);
            SetValueSilently(null);
            SetTextSilently(string.Empty);
            return true;
        }

        if (!NumericInputParser.TryParse(text, EffectiveDecimals, EffectiveFormat, AllowNegative, out var parsed, out var error))
        {
            SetInputError(error);
            return false;
        }

        SetInputError(NumericInputError.None);
        SetValueSilently(parsed);
        SetTextSilently(FormatValue(parsed));
        return true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        SelectAll();
    }

    // A mouse click into an unfocused box focuses it and selects all instead of placing the caret (§7.3).
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsKeyboardFocusWithin)
        {
            e.Handled = true;
            Focus();
        }

        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        Commit();
        base.OnLostKeyboardFocus(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Enter)
        {
            // Commit, then let Enter continue to the default action (e.g. "commit payment line").
            Commit();
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsAllowed(e.Text))
        {
            e.Handled = true;
        }

        base.OnPreviewTextInput(e);
    }

    /// <summary>Re-renders the text from <see cref="Value"/> (format or decimals changed).</summary>
    protected void RefreshText()
    {
        if (IsKeyboardFocusWithin || HasInputError)
        {
            return;
        }

        SetTextSilently(Value is { } value ? FormatValue(value) : string.Empty);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = (NumericBox)d;
        if (box._updatingText)
        {
            return;
        }

        // External change (ViewModel): show it formatted and drop any pending input error.
        box.SetInputError(NumericInputError.None);
        box.SetTextSilently(e.NewValue is decimal value ? box.FormatValue(value) : string.Empty);
        if (box.IsKeyboardFocusWithin)
        {
            box.SelectAll();
        }
    }

    private static void OnFormatInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((NumericBox)d).OnFormatChanged();

    /// <summary>Called when the currency format (or another formatting input) changes.</summary>
    protected virtual void OnFormatChanged() => RefreshText();

    private static void OnInputErrorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => d.SetValue(HasInputErrorPropertyKey, (NumericInputError)e.NewValue != NumericInputError.None);

    private void SetInputError(NumericInputError error)
    {
        SetValue(InputErrorPropertyKey, error);
        var expression = BindingOperations.GetBindingExpressionBase(this, ValueProperty);
        if (expression is null)
        {
            return;
        }

        if (error == NumericInputError.None)
        {
            Validation.ClearInvalid(expression);
        }
        else
        {
            Validation.MarkInvalid(expression, new ValidationError(InputErrorRule, expression, error, null));
        }
    }

    private void SetValueSilently(decimal? value)
    {
        _updatingText = true;
        try
        {
            SetCurrentValue(ValueProperty, value);
        }
        finally
        {
            _updatingText = false;
        }
    }

    private void SetTextSilently(string text)
    {
        _updatingText = true;
        try
        {
            SetCurrentValue(TextProperty, text);
        }
        finally
        {
            _updatingText = false;
        }
    }

    private bool IsAllowed(string text)
    {
        var format = EffectiveFormat;
        foreach (var c in text)
        {
            if (!NumericInputParser.IsAllowedCharacter(c, format, AllowNegative))
            {
                return false;
            }
        }

        return true;
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string pasted || !IsAllowed(pasted))
        {
            e.CancelCommand();
        }
    }

    /// <summary>Only identifies the error source for <see cref="Validation.MarkInvalid"/>; never runs as a rule.</summary>
    private sealed class NumericInputRule : ValidationRule
    {
        public override ValidationResult Validate(object value, CultureInfo cultureInfo) => ValidationResult.ValidResult;
    }
}
