using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// A state that replaces a whole area (DESIGN-SYSTEM §8.4, §8.6, §9.5, §11): 48 px icon, Type.TitleLarge heading,
/// one sentence, an action area (<c>Content</c>: Primary + optional Secondary/Ghost) and an optional
/// <see cref="Details"/> area (e.g. "Show details": error category and time only). Prose measure 560.
/// Template: Themes/Controls/BlockingState.xaml.
/// </summary>
public sealed class BlockingState : ContentControl
{
    public static readonly DependencyProperty IconKindProperty = DependencyProperty.Register(
        nameof(IconKind), typeof(string), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    /// <summary>Icon color (default Text.Muted); e.g. Brush.Status.Danger for "database unavailable".</summary>
    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(
        nameof(IconBrush), typeof(Brush), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(
        nameof(Heading), typeof(string), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty DetailsProperty = DependencyProperty.Register(
        nameof(Details), typeof(object), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty DetailsTemplateProperty = DependencyProperty.Register(
        nameof(DetailsTemplate), typeof(DataTemplate), typeof(BlockingState), new FrameworkPropertyMetadata(null));

    static BlockingState() => FocusableProperty.OverrideMetadata(typeof(BlockingState), new FrameworkPropertyMetadata(false));

    public string? IconKind
    {
        get => (string?)GetValue(IconKindProperty);
        set => SetValue(IconKindProperty, value);
    }

    public Brush? IconBrush
    {
        get => (Brush?)GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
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

    public object? Details
    {
        get => GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public DataTemplate? DetailsTemplate
    {
        get => (DataTemplate?)GetValue(DetailsTemplateProperty);
        set => SetValue(DetailsTemplateProperty, value);
    }
}
