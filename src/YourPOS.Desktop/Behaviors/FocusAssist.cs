using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace YourPOS.Desktop.Behaviors;

/// <summary>
/// <c>bhv:FocusAssist.IsInitialFocus="True"</c>: moves keyboard focus to the element once it is loaded and visible
/// (dialogs: the safe button, DESIGN-SYSTEM §7.8; forms: the first field, §10.3). Focus restoration on close is the
/// dialog host's job (WP3b), not this behavior's.
/// </summary>
public static class FocusAssist
{
    public static readonly DependencyProperty IsInitialFocusProperty = DependencyProperty.RegisterAttached(
        "IsInitialFocus", typeof(bool), typeof(FocusAssist), new PropertyMetadata(false, OnIsInitialFocusChanged));

    public static bool GetIsInitialFocus(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsInitialFocusProperty);
    }

    public static void SetIsInitialFocus(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsInitialFocusProperty, value);
    }

    private static void OnIsInitialFocusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        if (element.IsLoaded)
        {
            FocusLater(element);
        }
        else
        {
            element.Loaded += OnLoaded;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.Loaded -= OnLoaded;
        FocusLater(element);
    }

    // After layout (Input priority) so the element is visible and focusable when focus is requested.
    private static void FocusLater(FrameworkElement element)
        => element.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (element.IsVisible && element.Focusable)
            {
                Keyboard.Focus(element);
            }
        });
}
