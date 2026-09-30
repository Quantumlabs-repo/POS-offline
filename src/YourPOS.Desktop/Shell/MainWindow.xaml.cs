using System.Windows;

namespace YourPOS.Desktop.Shell;

/// <summary>Code-behind holds view concerns only (ARCHITECTURE §11.2); the ViewModel arrives through DI.</summary>
public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        InitializeComponent();
        Closed += (_, _) => viewModel.Dispose();
    }
}
