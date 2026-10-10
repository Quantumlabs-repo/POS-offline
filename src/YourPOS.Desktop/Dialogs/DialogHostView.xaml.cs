using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using YourPOS.Presentation.Dialogs;

namespace YourPOS.Desktop.Dialogs;

/// <summary>
/// View concerns of the dialog overlay (ARCHITECTURE §11.2): Esc cancels the current dialog, focus returns to the element
/// that had it when the dialog opened (DESIGN-SYSTEM §7.8, §10.3 rule 5), and the 120 ms fade-in plays only when Windows
/// client-area animation is on. [Win] verification (focus, animation, Narrator announcement).
/// </summary>
public partial class DialogHostView : UserControl
{
    private IInputElement? _invoker;

    public DialogHostView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyPropertyChanged oldHost)
        {
            oldHost.PropertyChanged -= OnHostChanged;
        }

        if (e.NewValue is INotifyPropertyChanged host)
        {
            host.PropertyChanged += OnHostChanged;
        }
    }

    private void OnHostChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DialogHostViewModel.Current) || sender is not DialogHostViewModel host)
        {
            return;
        }

        if (host.Current is not null && _invoker is null)
        {
            _invoker = Keyboard.FocusedElement;
            FadeIn();
        }
        else if (host.Current is null)
        {
            RestoreFocus();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is DialogHostViewModel { Current: { } dialog })
        {
            dialog.Cancel();
            e.Handled = true;
        }
    }

    private void FadeIn()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        var duration = (Duration)FindResource("Motion.Panel");
        Overlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = (IEasingFunction)FindResource("Motion.Ease") });
    }

    private void RestoreFocus()
    {
        var invoker = _invoker;
        _invoker = null;
        if (invoker is UIElement { IsVisible: true, Focusable: true } element)
        {
            element.Dispatcher.BeginInvoke(() => Keyboard.Focus(element), System.Windows.Threading.DispatcherPriority.Input);
        }
    }
}
