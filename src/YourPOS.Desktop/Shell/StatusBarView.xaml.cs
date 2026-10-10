using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using YourPOS.Presentation.Shell;

namespace YourPOS.Desktop.Shell;

public partial class StatusBarView : UserControl
{
    public StatusBarView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>
    /// The live setting is a view property but its value is ViewModel state (<c>IsAssertive</c>): errors interrupt, everything
    /// else is polite (DESIGN-SYSTEM §7.9). Applied on the message region whenever the flag changes.
    /// </summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is INotifyPropertyChanged oldModel)
        {
            oldModel.PropertyChanged -= OnModelChanged;
        }

        if (e.NewValue is INotifyPropertyChanged model)
        {
            model.PropertyChanged += OnModelChanged;
            ApplyLiveSetting();
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StatusBarViewModel.IsAssertive))
        {
            ApplyLiveSetting();
        }
    }

    private void ApplyLiveSetting()
    {
        if (DataContext is StatusBarViewModel model)
        {
            System.Windows.Automation.AutomationProperties.SetLiveSetting(
                Region,
                model.IsAssertive ? System.Windows.Automation.AutomationLiveSetting.Assertive : System.Windows.Automation.AutomationLiveSetting.Polite);
        }
    }
}
