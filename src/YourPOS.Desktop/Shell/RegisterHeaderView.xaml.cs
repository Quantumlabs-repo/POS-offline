using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Shell;

public partial class RegisterHeaderView : UserControl
{
    public RegisterHeaderView() => InitializeComponent();

    private void OnUserMenuClick(object sender, RoutedEventArgs e) => UserMenu.Open((Button)sender);
}
