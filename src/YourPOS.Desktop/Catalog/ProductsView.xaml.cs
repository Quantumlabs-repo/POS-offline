using System.Windows;
using System.Windows.Controls;
using YourPOS.Presentation.Catalog;

namespace YourPOS.Desktop.Catalog;

public partial class ProductsView : UserControl
{
    public ProductsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>The cost column exists for everyone but is only shown to users who may see cost (the queries send no cost to the others).</summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        => CostColumn.Visibility = e.NewValue is ProductsViewModel { ShowsCost: true } ? Visibility.Visible : Visibility.Collapsed;
}
