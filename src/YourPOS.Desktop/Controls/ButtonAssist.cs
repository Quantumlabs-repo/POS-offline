using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Attached properties read by the Button templates (Themes/Controls/Button.xaml, DESIGN-SYSTEM §7.1):
/// <list type="bullet">
/// <item><c>Icon</c> (Geometry) or <c>IconKind</c> (catalog name, preferred: picks the size variant and the RTL rule
/// automatically) for the leading icon; <c>IconMirrorInRtl</c> forces mirroring for a raw Geometry.</item>
/// <item><c>IsBusy</c>: Loading state. The label stays, a 16 px indeterminate glyph replaces the leading icon, the button
/// stops accepting pointer and Enter/Space input and its width does not change. The busy look wins over the disabled
/// look, so binding a CommunityToolkit <c>AsyncRelayCommand</c> (CanExecute false while running) keeps the Loading state
/// visible; that CanExecute is what blocks access keys and IsDefault activation.</item>
/// <item><c>KeyHint</c> + <c>KeyHintModifiers</c>: key-cap shown in the top-start corner of <c>Button.Function</c>
/// (and set as <c>AutomationProperties.AcceleratorKey</c> by the style).</item>
/// </list>
/// </summary>
public static class ButtonAssist
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached(
        "Icon", typeof(Geometry), typeof(ButtonAssist), new FrameworkPropertyMetadata(null, OnIconInputChanged));

    public static readonly DependencyProperty IconKindProperty = DependencyProperty.RegisterAttached(
        "IconKind", typeof(string), typeof(ButtonAssist), new FrameworkPropertyMetadata(null, OnIconInputChanged));

    public static readonly DependencyProperty IconMirrorInRtlProperty = DependencyProperty.RegisterAttached(
        "IconMirrorInRtl", typeof(bool), typeof(ButtonAssist), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.RegisterAttached(
        "IsBusy", typeof(bool), typeof(ButtonAssist), new FrameworkPropertyMetadata(false, OnIsBusyChanged));

    public static readonly DependencyProperty KeyHintProperty = DependencyProperty.RegisterAttached(
        "KeyHint", typeof(Key), typeof(ButtonAssist), new FrameworkPropertyMetadata(Key.None, OnKeyHintChanged));

    public static readonly DependencyProperty KeyHintModifiersProperty = DependencyProperty.RegisterAttached(
        "KeyHintModifiers", typeof(ModifierKeys), typeof(ButtonAssist), new FrameworkPropertyMetadata(ModifierKeys.None, OnKeyHintChanged));

    /// <summary>Leading icon size: 16 (Compact/Regular), 20 (Large), 24 (XL); set by the size styles (§6).</summary>
    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.RegisterAttached(
        "IconSize", typeof(double), typeof(ButtonAssist), new FrameworkPropertyMetadata(16d));

    /// <summary>State fills used by the shared Button template; set by the variant styles, not by views.</summary>
    public static readonly DependencyProperty HoverBackgroundProperty = DependencyProperty.RegisterAttached(
        "HoverBackground", typeof(Brush), typeof(ButtonAssist), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty PressedBackgroundProperty = DependencyProperty.RegisterAttached(
        "PressedBackground", typeof(Brush), typeof(ButtonAssist), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty DisabledBackgroundProperty = DependencyProperty.RegisterAttached(
        "DisabledBackground", typeof(Brush), typeof(ButtonAssist), new FrameworkPropertyMetadata(null));

    private static readonly DependencyPropertyKey HasIconPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "HasIcon", typeof(bool), typeof(ButtonAssist), new FrameworkPropertyMetadata(false));

    /// <summary>True when Icon or IconKind is set (templates collapse the icon slot otherwise).</summary>
    public static readonly DependencyProperty HasIconProperty = HasIconPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey KeyHintTextPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "KeyHintText", typeof(string), typeof(ButtonAssist), new FrameworkPropertyMetadata(string.Empty));

    /// <summary>Formatted key-cap text ("F12", "Ctrl+B"), from <see cref="KeyGestureText"/>; empty when no hint.</summary>
    public static readonly DependencyProperty KeyHintTextProperty = KeyHintTextPropertyKey.DependencyProperty;

    public static Geometry? GetIcon(DependencyObject element) => (Geometry?)Checked(element).GetValue(IconProperty);

    public static void SetIcon(DependencyObject element, Geometry? value) => Checked(element).SetValue(IconProperty, value);

    public static string? GetIconKind(DependencyObject element) => (string?)Checked(element).GetValue(IconKindProperty);

    public static void SetIconKind(DependencyObject element, string? value) => Checked(element).SetValue(IconKindProperty, value);

    public static bool GetIconMirrorInRtl(DependencyObject element) => (bool)Checked(element).GetValue(IconMirrorInRtlProperty);

    public static void SetIconMirrorInRtl(DependencyObject element, bool value) => Checked(element).SetValue(IconMirrorInRtlProperty, value);

    public static bool GetIsBusy(DependencyObject element) => (bool)Checked(element).GetValue(IsBusyProperty);

    public static void SetIsBusy(DependencyObject element, bool value) => Checked(element).SetValue(IsBusyProperty, value);

    public static Key GetKeyHint(DependencyObject element) => (Key)Checked(element).GetValue(KeyHintProperty);

    public static void SetKeyHint(DependencyObject element, Key value) => Checked(element).SetValue(KeyHintProperty, value);

    public static ModifierKeys GetKeyHintModifiers(DependencyObject element) => (ModifierKeys)Checked(element).GetValue(KeyHintModifiersProperty);

    public static void SetKeyHintModifiers(DependencyObject element, ModifierKeys value) => Checked(element).SetValue(KeyHintModifiersProperty, value);

    public static double GetIconSize(DependencyObject element) => (double)Checked(element).GetValue(IconSizeProperty);

    public static void SetIconSize(DependencyObject element, double value) => Checked(element).SetValue(IconSizeProperty, value);

    public static Brush? GetHoverBackground(DependencyObject element) => (Brush?)Checked(element).GetValue(HoverBackgroundProperty);

    public static void SetHoverBackground(DependencyObject element, Brush? value) => Checked(element).SetValue(HoverBackgroundProperty, value);

    public static Brush? GetPressedBackground(DependencyObject element) => (Brush?)Checked(element).GetValue(PressedBackgroundProperty);

    public static void SetPressedBackground(DependencyObject element, Brush? value) => Checked(element).SetValue(PressedBackgroundProperty, value);

    public static Brush? GetDisabledBackground(DependencyObject element) => (Brush?)Checked(element).GetValue(DisabledBackgroundProperty);

    public static void SetDisabledBackground(DependencyObject element, Brush? value) => Checked(element).SetValue(DisabledBackgroundProperty, value);

    public static bool GetHasIcon(DependencyObject element) => (bool)Checked(element).GetValue(HasIconProperty);

    public static string GetKeyHintText(DependencyObject element) => (string)Checked(element).GetValue(KeyHintTextProperty);

    private static DependencyObject Checked(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnIconInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => d.SetValue(HasIconPropertyKey, d.GetValue(IconProperty) is not null || !string.IsNullOrWhiteSpace((string?)d.GetValue(IconKindProperty)));

    private static void OnKeyHintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => d.SetValue(KeyHintTextPropertyKey, KeyGestureText.Format(GetKeyHint(d), GetKeyHintModifiers(d)));

    // A busy button ignores pointer input and Enter/Space; it stays focusable so focus is never lost while it works.
    private static void OnIsBusyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        if (e.NewValue is true)
        {
            element.PreviewKeyDown += OnBusyPreviewKeyDown;
            element.SetCurrentValue(UIElement.IsHitTestVisibleProperty, false);
        }
        else
        {
            element.PreviewKeyDown -= OnBusyPreviewKeyDown;
            element.ClearValue(UIElement.IsHitTestVisibleProperty);
        }
    }

    private static void OnBusyPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
        }
    }
}
