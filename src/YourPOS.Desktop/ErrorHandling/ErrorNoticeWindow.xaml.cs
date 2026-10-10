using System.Windows;
using YourPOS.Presentation.Errors;

namespace YourPOS.Desktop.ErrorHandling;

/// <summary>View only: closing the notice is a view concern (ARCHITECTURE §11.2).</summary>
public partial class ErrorNoticeWindow : Window
{
    public ErrorNoticeWindow(ErrorNoticeViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
