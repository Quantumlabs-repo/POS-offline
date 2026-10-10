using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Shell;

public partial class TopBarView : UserControl
{
    public TopBarView() => InitializeComponent();

    /// <summary>The user button opens its context menu below itself (a view concern).</summary>
    private void OnUserMenuClick(object sender, RoutedEventArgs e) => UserMenu.Open((Button)sender);
}
