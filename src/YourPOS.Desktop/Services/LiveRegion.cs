using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace YourPOS.Desktop.Services;

/// <summary>
/// Status-bar announcements (DESIGN-SYSTEM §7.9, §12.1): the region's <c>AutomationProperties.LiveSetting</c> comes from the
/// ViewModel (Assertive for errors, otherwise Polite); binding <see cref="NotifyProperty"/> to the message raises
/// <c>LiveRegionChanged</c> each time the message changes, so Narrator reads it. [Win] verification with Narrator.
/// </summary>
public static class LiveRegion
{
    public static readonly DependencyProperty NotifyProperty = DependencyProperty.RegisterAttached(
        "Notify", typeof(object), typeof(LiveRegion), new PropertyMetadata(null, OnNotifyChanged));

    public static object? GetNotify(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(NotifyProperty);
    }

    public static void SetNotify(DependencyObject element, object? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(NotifyProperty, value);
    }

    private static void OnNotifyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || e.NewValue is null)
        {
            return;
        }

        // After layout so the new text is in the automation tree when the event is handled.
        element.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            UIElementAutomationPeer.FromElement(element)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged));
    }
}
