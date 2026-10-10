using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Status badge (DESIGN-SYSTEM §7.10): 20 high, radius 4, Type.Caption.Strong, subtle background + matching
/// foreground, optional 12 px icon. Always text, never a bare dot. Template: Themes/Controls/Badge.xaml.
/// </summary>
public sealed class Badge : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(Badge), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty VariantProperty = DependencyProperty.Register(
        nameof(Variant), typeof(BadgeVariant), typeof(Badge), new FrameworkPropertyMetadata(BadgeVariant.Neutral));

    public static readonly DependencyProperty IconKindProperty = DependencyProperty.Register(
        nameof(IconKind), typeof(string), typeof(Badge), new FrameworkPropertyMetadata(null));

    static Badge() => FocusableProperty.OverrideMetadata(typeof(Badge), new FrameworkPropertyMetadata(false));

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public BadgeVariant Variant
    {
        get => (BadgeVariant)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    public string? IconKind
    {
        get => (string?)GetValue(IconKindProperty);
        set => SetValue(IconKindProperty, value);
    }
}
