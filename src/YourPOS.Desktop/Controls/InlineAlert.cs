using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Inline alert (DESIGN-SYSTEM §7.11): subtle status background, 1 px border in the status foreground at 30 %, 16 px
/// status icon, Type.Body <see cref="Message"/>, optional action (<c>Content</c>, a Ghost button) at the end. Full
/// width, no thick colored side border. Template: Themes/Controls/InlineAlert.xaml.
/// </summary>
public sealed class InlineAlert : ContentControl
{
    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(StatusSeverity), typeof(InlineAlert), new FrameworkPropertyMetadata(StatusSeverity.Info));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(InlineAlert), new FrameworkPropertyMetadata(null));

    static InlineAlert() => FocusableProperty.OverrideMetadata(typeof(InlineAlert), new FrameworkPropertyMetadata(false));

    public StatusSeverity Severity
    {
        get => (StatusSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
