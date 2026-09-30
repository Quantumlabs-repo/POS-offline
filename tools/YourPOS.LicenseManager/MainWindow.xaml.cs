using System.Windows;

namespace YourPOS.LicenseManager;

/// <summary>Placeholder window. Phase 15 builds the License Manager (customers, device binding, signing, export).</summary>
public partial class MainWindow : Window
{
    private const string WindowTitle = "YourPOS License Manager";

    public MainWindow()
    {
        InitializeComponent();
        Title = WindowTitle;
    }
}
