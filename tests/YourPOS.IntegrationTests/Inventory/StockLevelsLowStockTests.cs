using YourPOS.Application.Authorization;
using YourPOS.Application.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// The Inventory screen's "low stock only" view is a server-side filter of <see cref="GetStockLevelsQuery"/>: the Arabic
/// normalized search and the paging count apply to the low-stock set itself, not to a truncated client-side list.
/// </summary>
public sealed class StockLevelsLowStockTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Low_stock_only_filters_in_the_database_and_still_uses_the_normalized_search()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        var lowArabic = await host.CreateProductAsync("أحمد شاي", minStock: 5m);
        var lowOther = await host.CreateProductAsync("Rice", minStock: 5m);
        var plentiful = await host.CreateProductAsync("أحمد قهوة", minStock: 5m);
        await host.AdjustAsync(lowArabic, StockAdjustmentKind.InitialStock, 2m, 1m);
        await host.AdjustAsync(lowOther, StockAdjustmentKind.InitialStock, 1m, 1m);
        await host.AdjustAsync(plentiful, StockAdjustmentKind.InitialStock, 50m, 1m);

        var low = await host.QueryOkAsync(new GetStockLevelsQuery(LowStockOnly: true));
        low.Items.Select(row => row.ProductId).ShouldBe([lowArabic, lowOther], ignoreOrder: true);
        low.TotalCount.ShouldBe(2);

        var searched = await host.QueryOkAsync(new GetStockLevelsQuery("احمد", LowStockOnly: true));
        searched.Items.Select(row => row.ProductId).ShouldBe([lowArabic]);
        searched.TotalCount.ShouldBe(1);
    }
}
