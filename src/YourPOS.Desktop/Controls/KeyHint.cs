using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Key-cap hint (DESIGN-SYSTEM §7.14): shows <see cref="Key"/> + <see cref="Modifiers"/> as untranslated, always-LTR
/// key text ("F12", "Ctrl+B", "Del"), Type.Caption.Strong, 18 high, 1 px Border.Control, radius 4. Its position
/// mirrors with the layout; its text never does. Template: Themes/Controls/KeyHint.xaml.
/// </summary>
public sealed class KeyHint : Control
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(
        nameof(Key), typeof(Key), typeof(KeyHint), new FrameworkPropertyMetadata(Key.None, OnGestureChanged));

    public static readonly DependencyProperty ModifiersProperty = DependencyProperty.Register(
        nameof(Modifiers), typeof(ModifierKeys), typeof(KeyHint), new FrameworkPropertyMetadata(ModifierKeys.None, OnGestureChanged));

    /// <summary>
    /// An already-formatted, untranslated key name such as <c>Ctrl+B</c> or <c>Ctrl+1–9</c> (the F1 shortcut sheet and the
    /// status bar receive these as text from ViewModels). When set it wins over <see cref="Key"/> and <see cref="Modifiers"/>.
    /// </summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(KeyHint), new FrameworkPropertyMetadata(null, OnGestureChanged));

    private static readonly DependencyPropertyKey DisplayTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(DisplayText), typeof(string), typeof(KeyHint), new FrameworkPropertyMetadata(string.Empty));

    public static readonly DependencyProperty DisplayTextProperty = DisplayTextPropertyKey.DependencyProperty;

    static KeyHint() => FocusableProperty.OverrideMetadata(typeof(KeyHint), new FrameworkPropertyMetadata(false));

    public Key Key
    {
        get => (Key)GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    public ModifierKeys Modifiers
    {
        get => (ModifierKeys)GetValue(ModifiersProperty);
        set => SetValue(ModifiersProperty, value);
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string DisplayText => (string)GetValue(DisplayTextProperty);

    private static void OnGestureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var hint = (KeyHint)d;
        hint.SetValue(DisplayTextPropertyKey, string.IsNullOrEmpty(hint.Text) ? KeyGestureText.Format(hint.Key, hint.Modifiers) : hint.Text);
    }
}
