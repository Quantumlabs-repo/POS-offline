using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YourPOS.Desktop.Behaviors;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Attached properties for text inputs (DESIGN-SYSTEM §7.2, §13.8), read by Themes/Controls/TextBox.xaml:
/// <list type="bullet">
/// <item><c>Placeholder</c>: hint text (from <c>{loc:Tr}</c>) shown in Text.Muted while the field is empty. Works for
/// TextBox and PasswordBox (<c>IsEmpty</c> is maintained for both).</item>
/// <item><c>Direction</c>: <see cref="InputDirection.Auto"/> (direction from the first strong character, via
/// <see cref="TextDirection"/>) or <see cref="InputDirection.Ltr"/> (fixed LTR + IME off for codes, phone, email,
/// username; the text and placeholder still sit at the UI start edge, and <c>IsUiRightToLeft</c> lets templates keep
/// adornments such as the scan icon at the UI start edge).</item>
/// <item><c>LeadingIconKind</c>: an icon at the start of the field (scan box barcode, search magnifier).</item>
/// </list>
/// </summary>
public static class InputAssist
{
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.RegisterAttached(
        "Placeholder", typeof(string), typeof(InputAssist), new FrameworkPropertyMetadata(null, OnPlaceholderChanged));

    public static readonly DependencyProperty DirectionProperty = DependencyProperty.RegisterAttached(
        "Direction", typeof(InputDirection), typeof(InputAssist), new FrameworkPropertyMetadata(InputDirection.Inherit, OnDirectionChanged));

    public static readonly DependencyProperty LeadingIconKindProperty = DependencyProperty.RegisterAttached(
        "LeadingIconKind", typeof(string), typeof(InputAssist), new FrameworkPropertyMetadata(null));

    private static readonly DependencyPropertyKey IsEmptyPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsEmpty", typeof(bool), typeof(InputAssist), new FrameworkPropertyMetadata(true));

    /// <summary>True while a PasswordBox/TextBox with a placeholder has no content.</summary>
    public static readonly DependencyProperty IsEmptyProperty = IsEmptyPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey IsUiRightToLeftPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsUiRightToLeft", typeof(bool), typeof(InputAssist), new FrameworkPropertyMetadata(false));

    /// <summary>For fixed-LTR fields: true when the surrounding UI is right-to-left.</summary>
    public static readonly DependencyProperty IsUiRightToLeftProperty = IsUiRightToLeftPropertyKey.DependencyProperty;

    private static readonly DependencyProperty UiFlowDirectionProperty = DependencyProperty.RegisterAttached(
        "UiFlowDirection", typeof(FlowDirection), typeof(InputAssist),
        new FrameworkPropertyMetadata(FlowDirection.LeftToRight, OnUiFlowDirectionChanged));

    public static string? GetPlaceholder(DependencyObject element) => (string?)Checked(element).GetValue(PlaceholderProperty);

    public static void SetPlaceholder(DependencyObject element, string? value) => Checked(element).SetValue(PlaceholderProperty, value);

    public static InputDirection GetDirection(DependencyObject element) => (InputDirection)Checked(element).GetValue(DirectionProperty);

    public static void SetDirection(DependencyObject element, InputDirection value) => Checked(element).SetValue(DirectionProperty, value);

    public static string? GetLeadingIconKind(DependencyObject element) => (string?)Checked(element).GetValue(LeadingIconKindProperty);

    public static void SetLeadingIconKind(DependencyObject element, string? value) => Checked(element).SetValue(LeadingIconKindProperty, value);

    public static bool GetIsEmpty(DependencyObject element) => (bool)Checked(element).GetValue(IsEmptyProperty);

    public static bool GetIsUiRightToLeft(DependencyObject element) => (bool)Checked(element).GetValue(IsUiRightToLeftProperty);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnPlaceholderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        switch (d)
        {
            case PasswordBox passwordBox:
                passwordBox.PasswordChanged -= OnPasswordChanged;
                passwordBox.PasswordChanged += OnPasswordChanged;
                passwordBox.SetValue(IsEmptyPropertyKey, IsPasswordEmpty(passwordBox));
                break;
            case TextBox textBox:
                textBox.TextChanged -= OnTextChanged;
                textBox.TextChanged += OnTextChanged;
                textBox.SetValue(IsEmptyPropertyKey, string.IsNullOrEmpty(textBox.Text));
                break;
        }
    }

    // Handlers live on the element itself (subscriber == publisher), so they cannot leak it.
    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        box.SetValue(IsEmptyPropertyKey, IsPasswordEmpty(box));
    }

    // SecurePassword is a disposable copy; the clear-text Password string is never materialized here.
    private static bool IsPasswordEmpty(PasswordBox box)
    {
        using var password = box.SecurePassword;
        return password.Length == 0;
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        box.SetValue(IsEmptyPropertyKey, string.IsNullOrEmpty(box.Text));
    }

    private static void OnDirectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        switch ((InputDirection)e.NewValue)
        {
            case InputDirection.Auto:
                ClearLtr(element);
                TextDirection.SetAuto(element, true);
                break;
            case InputDirection.Ltr:
                TextDirection.SetAuto(element, false);
                element.FlowDirection = FlowDirection.LeftToRight;
                InputMethod.SetIsInputMethodEnabled(element, false);
                TextDirection.BindUiFlowDirection(element, UiFlowDirectionProperty);
                break;
            default:
                TextDirection.SetAuto(element, false);
                ClearLtr(element);
                break;
        }
    }

    private static void ClearLtr(FrameworkElement element)
    {
        System.Windows.Data.BindingOperations.ClearBinding(element, UiFlowDirectionProperty);
        element.ClearValue(FrameworkElement.FlowDirectionProperty);
        element.ClearValue(InputMethod.IsInputMethodEnabledProperty);
        element.ClearValue(IsUiRightToLeftPropertyKey);
        TextDirection.SetDiffersFromUi(element, false);
        if (element is TextBox textBox)
        {
            textBox.ClearValue(TextBox.TextAlignmentProperty);
        }
    }

    // Fixed-LTR field inside an RTL UI: keep its text (and the placeholder, which follows HorizontalContentAlignment
    // in the template) at the UI start edge, which is the physical right.
    private static void OnUiFlowDirectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (GetDirection(d) != InputDirection.Ltr || d is not FrameworkElement element)
        {
            return;
        }

        var rightToLeft = (FlowDirection)e.NewValue == FlowDirection.RightToLeft;
        element.SetValue(IsUiRightToLeftPropertyKey, rightToLeft);
        TextDirection.SetDiffersFromUi(element, rightToLeft);
        if (element is TextBox textBox)
        {
            textBox.SetCurrentValue(TextBox.TextAlignmentProperty, TextDirection.StartAlignment(FlowDirection.LeftToRight, (FlowDirection)e.NewValue));
        }
    }
}
