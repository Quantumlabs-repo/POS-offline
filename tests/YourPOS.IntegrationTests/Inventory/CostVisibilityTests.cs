using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// P5-2 end to end (SECURITY.md §7.2 "Cashier view excludes cost price"): the same queries return cost data to a Manager
/// and null cost data to a Cashier, enforced by the Application handlers over the real SQL.
/// </summary>
public sealed class CostVisibilityTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_cashier_sees_no_cost_and_a_manager_does()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        var manager = await host.SignInAsNewAsync(SystemRole.Manager);
        var productId = await host.CreateProductAsync("Chocolate bar", price: 1.5m, barcodes: "6001234567890");
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 20m, unitCost: 0.7525m);
        await host.AdjustAsync(productId, StockAdjustmentKind.Damage, 1m, reason: "melted");
        var cashier = await host.AddUserAsync(SystemRole.Cashier);

        var managerView = await ViewAsync(host);
        managerView.Details.AverageCost.ShouldBe(0.7525m);
        managerView.Movements.Items.Count.ShouldBe(2);
        managerView.Movements.Items.ShouldAllBe(row => row.UnitCost == 0.7525m);
        managerView.Search.ShouldHaveSingleItem().AverageCost.ShouldBe(0.7525m);
        managerView.List.Items.ShouldHaveSingleItem().AverageCost.ShouldBe(0.7525m);
        var managerLevel = managerView.Levels.Items.ShouldHaveSingleItem();
        managerLevel.AverageCost.ShouldBe(0.7525m);
        managerLevel.StockValue.ShouldNotBeNull();

        host.SignIn(cashier, SystemRole.Cashier);
        var cashierView = await ViewAsync(host);
        cashierView.Details.AverageCost.ShouldBeNull();
        cashierView.Details.QuantityOnHand.ShouldBe(19m, "everything but cost stays visible");
        cashierView.Movements.Items.Count.ShouldBe(2);
        cashierView.Movements.Items.ShouldAllBe(row => row.UnitCost == null);
        cashierView.Movements.Items.ShouldAllBe(row => row.UserId == manager.Id);
        cashierView.Search.ShouldHaveSingleItem().AverageCost.ShouldBeNull();
        cashierView.List.Items.ShouldHaveSingleItem().AverageCost.ShouldBeNull();
        var cashierLevel = cashierView.Levels.Items.ShouldHaveSingleItem();
        cashierLevel.AverageCost.ShouldBeNull();
        cashierLevel.StockValue.ShouldBeNull();
        (await host.QueryOkAsync(new FindProductByBarcodeQuery("6001234567890"))).ProductId.ShouldBe(productId);

        async Task<View> ViewAsync(ApplicationHost h) => new(
            await h.QueryOkAsync(new GetProductDetailsQuery(productId)),
            await h.QueryOkAsync(new GetStockMovementsQuery(ProductId: productId)),
            await h.QueryOkAsync(new SearchProductsQuery("chocolate")),
            await h.QueryOkAsync(new ListProductsQuery()),
            await h.QueryOkAsync(new GetStockLevelsQuery()));
    }

    private sealed record View(
        ProductDetailsDto Details,
        YourPOS.Application.Common.PagedResult<StockMovementDto> Movements,
        IReadOnlyList<ProductSummaryDto> Search,
        YourPOS.Application.Common.PagedResult<ProductSummaryDto> List,
        YourPOS.Application.Common.PagedResult<StockLevelDto> Levels);
}
