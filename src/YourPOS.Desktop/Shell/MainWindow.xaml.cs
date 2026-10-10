using System.Windows;
using System.Windows.Input;
using YourPOS.Presentation.Shell;

namespace YourPOS.Desktop.Shell;

/// <summary>
/// Code-behind holds view concerns only (ARCHITECTURE §11.2): the ViewModel arrives through DI, F6 cycles the shell regions
/// (DESIGN-SYSTEM §10.3 rule 4), and a click on the window starts the startup sequence once the window is shown.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        Closed += (_, _) => viewModel.Shell.Dispose();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>F6 / Shift+F6: rail, page content, status bar (back office); a no-op while a dialog is open.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F6 || _viewModel.DialogHost.IsDialogOpen)
        {
            return;
        }

        if (FindShellView() is { } shell)
        {
            shell.CycleRegion(backwards: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
        }
    }

    private ShellView? FindShellView() => VisualTreeWalker.Find<ShellView>(this);
}
