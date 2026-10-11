using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Navigation;

namespace YourPOS.Presentation.Tests.Catalog;

public sealed class CatalogRegistrationTests
{
    [Fact]
    public void TheDestinations_AreOperationsPages_WithTheirViewPermissions()
    {
        var services = new ServiceCollection();
        services.AddCatalogPresentation();

        var destinations = services.Where(d => d.ServiceType == typeof(NavigationDestination)).Select(d => (NavigationDestination)d.ImplementationInstance!).ToList();

        destinations.Select(d => (d.Id, d.RequiredPermission, d.Group, d.ViewModelType)).ShouldBe(
        [
            (WellKnownDestinations.Products, PermissionCodes.ProductsView, NavigationGroup.Operations, typeof(ProductsViewModel)),
            (WellKnownDestinations.Categories, PermissionCodes.ProductsView, NavigationGroup.Operations, typeof(CategoriesViewModel)),
            (WellKnownDestinations.Inventory, PermissionCodes.InventoryView, NavigationGroup.Operations, typeof(InventoryViewModel)),
        ]);
        services.Any(d => d.ServiceType == typeof(IStockAdjustmentLauncher)).ShouldBeTrue();
    }
}
