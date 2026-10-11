using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Navigation;

namespace YourPOS.Presentation.Catalog;

public static class CatalogPresentationExtensions
{
    /// <summary>
    /// Registers Phase 5: the Products, Categories and Inventory destinations (Operations group) and the shared stock
    /// adjustment launcher. Call after <c>AddPresentation</c>.
    /// </summary>
    public static IServiceCollection AddCatalogPresentation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IStockAdjustmentLauncher, StockAdjustmentLauncher>();

        services.AddNavigationDestination<ProductsViewModel>(
            WellKnownDestinations.Products, "Products.Title", "Box", PermissionCodes.ProductsView, NavigationGroup.Operations, 20);
        services.AddNavigationDestination<CategoriesViewModel>(
            WellKnownDestinations.Categories, "Categories.Title", "Board", PermissionCodes.ProductsView, NavigationGroup.Operations, 30);
        services.AddNavigationDestination<InventoryViewModel>(
            WellKnownDestinations.Inventory, "Inventory.Title", "BoxMultiple", PermissionCodes.InventoryView, NavigationGroup.Operations, 40);
        return services;
    }
}
