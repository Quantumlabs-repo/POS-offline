using System.Windows;
using System.Windows.Controls;
using YourPOS.Presentation.Inventory;

namespace YourPOS.Desktop.Inventory;

public partial class InventoryView : UserControl
{
    public InventoryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>Cost columns exist for everyone but are shown only to users who may see cost.</summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var visibility = e.NewValue is InventoryViewModel { ShowsCost: true } ? Visibility.Visible : Visibility.Collapsed;
        AverageCostColumn.Visibility = visibility;
        StockValueColumn.Visibility = visibility;
        UnitCostColumn.Visibility = visibility;
    }
}
