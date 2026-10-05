using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>The authoritative stock ledger and its cache (DATABASE.md §7; R3, R13, U7, D3).</summary>
public sealed class StockLedgerTests(PostgresFixture postgres)
{
    private static readonly TimeSpan CompletionLimit = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Apply_under_the_row_lock_posts_one_movement_with_running_balance_and_unit_cost()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        var product = await services.AddProductAsync("Flour");

        await services.AddInitialStockAsync(product.Id, owner.Id, 12.5m, unitCost: 1.2345m);
        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var item = (await scope.Inventory.GetForUpdateAsync([product.Id], Ct)).Single();
            item.QuantityOnHand.ShouldBe(new Quantity(12.5m));
            var damage = item.Apply(StockMovementType.Damage, new Quantity(-0.5m), new Money(1.2345m), StockMovementSource.None, owner.Id, "  torn bag ", false, services.Now()).Value;
            scope.Inventory.AddMovement(damage);

            // D3: a stock-reducing adjustment may never end below zero, whatever the sale setting.
            item.Apply(StockMovementType.Adjustment, new Quantity(-13m), Money.Zero, StockMovementSource.None, owner.Id, "count", true, services.Now())
                .Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("""
            SELECT movement_type || ':' || quantity_change || ':' || quantity_after || ':' || unit_cost || ':' || coalesce(reason, '-')
            FROM pos.stock_movements WHERE product_id = @id ORDER BY seq
            """, new { id = product.Id })).ShouldBe(["INITIAL_STOCK:12.500:12.500:1.2345:-", "DAMAGE:-0.500:12.000:1.2345:torn bag"]);
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = product.Id })).ShouldBe(12m);
    }

    [Fact]
    public async Task Two_concurrent_sales_on_one_product_produce_a_consistent_running_balance_in_seq_order()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 10m);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var sales = new[] { 2m, 3m }.Select(quantity => Task.Run(async () =>
        {
            await start.Task;
            return await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, quantity)]);
        }, Ct)).ToArray();
        start.SetResult();
        await Task.WhenAll(sales).WaitAsync(CompletionLimit, Ct);

        await using var app = await db.OpenAppAsync();
        var ledger = await app.ListAsync<decimal, decimal>(
            "SELECT quantity_change, quantity_after FROM pos.stock_movements WHERE product_id = @id ORDER BY seq", new { id = store.ProductA.Id });
        ledger.Count.ShouldBe(3);
        ledger[0].ShouldBe((10m, 10m));
        var running = 10m;
        foreach (var (change, after) in ledger.Skip(1))
        {
            running += change;
            after.ShouldBe(running);
        }

        running.ShouldBe(5m);
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = store.ProductA.Id })).ShouldBe(5m);
        await using var scope = services.Scope();
        (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Negative_sales_are_allowed_when_configured_and_reconcile()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 1m);

        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 3m)]);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = store.ProductA.Id })).ShouldBe(-2m);
        await using var scope = services.Scope();
        (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Cache_versus_ledger_reconciliation_reports_a_tampered_cache()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 10m);
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 4m)]);
        await using (var scope = services.Scope())
        {
            (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
        }

        // The app role CAN update the cache (it is mutable), which is exactly why reconciliation exists.
        await using var app = await db.OpenAppAsync();
        await app.ExecAsync("UPDATE pos.inventory_items SET quantity_on_hand = 99 WHERE product_id = @id", new { id = store.ProductA.Id });

        await using (var scope = services.Scope())
        {
            (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBe(
                [new YourPOS.Application.Abstractions.Persistence.InventoryDiscrepancy(store.ProductA.Id, 99m, 6m, 6m)]);
        }
    }

    [Fact]
    public async Task The_ledger_is_append_only_for_the_app_role()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await using var app = await db.OpenAppAsync();

        await app.ShouldBeDeniedAsync("UPDATE pos.stock_movements SET quantity_change = 1");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.stock_movements");
        await app.ShouldFailAsync(
            "INSERT INTO pos.stock_movements (id, seq, product_id, movement_type, quantity_change, quantity_after, unit_cost, user_id, occurred_at) VALUES (gen_random_uuid(), 1, @p, 'ADJUSTMENT', 1, 1, 0, @u, now())",
            "428C9" /* generated_always: seq is GENERATED ALWAYS AS IDENTITY */, args: new { p = store.ProductA.Id, u = store.Owner.Id });
    }

    [Fact]
    public async Task Sale_item_unit_cost_is_a_snapshot()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);

        await using var owner = await db.OpenOwnerAsync();
        var snapshot = await owner.ScalarAsync<decimal>("SELECT unit_cost FROM pos.sale_items WHERE sale_id = @id", new { id = sale.Id });
        await owner.ExecAsync("UPDATE pos.products SET average_cost = average_cost + 7, name = 'Renamed' WHERE id = @id", new { id = store.ProductA.Id });

        await using var scope = services.Scope();
        var reloaded = (await scope.Sales.GetAsync(sale.Id, Ct))!;
        var line = reloaded.Items.Single();
        line.UnitCost.Amount.ShouldBe(snapshot);
        line.ProductName.ShouldBe("Product A");
        (await owner.ScalarAsync<decimal>(
            "SELECT unit_cost FROM pos.stock_movements WHERE sale_item_id = @id", new { id = line.Id })).ShouldBe(snapshot);
    }
}
