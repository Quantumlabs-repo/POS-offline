using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Shell license banner (DESIGN-SYSTEM §5.2 license table, §7.11, §8.4): full width, 40 high, 24 px icon, one line of
/// <see cref="Message"/>, optional action as <c>Content</c> (Secondary button) at the end edge. Colors come from
/// <see cref="Severity"/>: Warning (subtle warning fill, dismissible per day), Grace (warning fill), Restricted
/// (Banner.Restricted fill). An optional dismiss button is shown when <see cref="IsDismissible"/> is true and raises
/// <see cref="DismissRequestedEvent"/>. The message wraps rather than truncates (long Arabic copy), growing the banner.
/// Template: Themes/Controls/Banner.xaml.
/// </summary>
public sealed class Banner : ContentControl
{
    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(BannerSeverity), typeof(Banner), new FrameworkPropertyMetadata(BannerSeverity.Warning));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(Banner), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty IsDismissibleProperty = DependencyProperty.Register(
        nameof(IsDismissible), typeof(bool), typeof(Banner), new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty DismissCommandProperty = DependencyProperty.Register(
        nameof(DismissCommand), typeof(System.Windows.Input.ICommand), typeof(Banner), new FrameworkPropertyMetadata(null));

    public static readonly RoutedEvent DismissRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(DismissRequested), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Banner));

    static Banner() => FocusableProperty.OverrideMetadata(typeof(Banner), new FrameworkPropertyMetadata(false));

    public event RoutedEventHandler DismissRequested
    {
        add => AddHandler(DismissRequestedEvent, value);
        remove => RemoveHandler(DismissRequestedEvent, value);
    }

    public BannerSeverity Severity
    {
        get => (BannerSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public bool IsDismissible
    {
        get => (bool)GetValue(IsDismissibleProperty);
        set => SetValue(IsDismissibleProperty, value);
    }

    /// <summary>Executed by the dismiss button (a ViewModel command). The routed event is raised as well.</summary>
    public System.Windows.Input.ICommand? DismissCommand
    {
        get => (System.Windows.Input.ICommand?)GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }
}
