using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// "Nothing yet" / "no results" state inside a grid or list (DESIGN-SYSTEM §7.6, §11): 48 px icon in Text.Muted, one
/// heading (Type.BodyLarge.Strong), one sentence, optional action as <c>Content</c> (one Secondary button, e.g.
/// "Add product" or "Clear filters"). Template: Themes/Controls/EmptyState.xaml.
/// </summary>
public sealed class EmptyState : ContentControl
{
    public static readonly DependencyProperty IconKindProperty = DependencyProperty.Register(
        nameof(IconKind), typeof(string), typeof(EmptyState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(
        nameof(Heading), typeof(string), typeof(EmptyState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(EmptyState), new FrameworkPropertyMetadata(null));

    static EmptyState() => FocusableProperty.OverrideMetadata(typeof(EmptyState), new FrameworkPropertyMetadata(false));

    public string? IconKind
    {
        get => (string?)GetValue(IconKindProperty);
        set => SetValue(IconKindProperty, value);
    }

    public string? Heading
    {
        get => (string?)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
