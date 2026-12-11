using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// Stock commands under the D2 step-3 row lock (DATABASE.md §9, ARCHITECTURE §8 B6). A holder transaction on the owner
/// connection keeps the inventory row locked until every command is observed waiting for it
/// (<see cref="LockWaits"/>), so the commands genuinely contend; then the lock is released and the outcome checked.
/// </summary>
public sealed class InventoryConcurrencyTests(PostgresFixture postgres)
{
    private static readonly TimeSpan CompletionLimit = LockWaits.FailureTimeout;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_concurrent_decreases_that_together_exceed_the_stock_admit_exactly_one()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var productId = await host.CreateProductAsync("Eggs x30");
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 10m, unitCost: 3m);

        var results = await RunWhileRowIsLockedAsync(db, productId,
            () => host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.Decrease, 6m, null, "first")),
            () => host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.Decrease, 6m, null, "second")));

        results.Count(result => result.IsSuccess).ShouldBe(1);
        var loser = results.Single(result => result.IsFailure).Error!;
        loser.Category.ShouldBe(ErrorCategory.BusinessRule);
        loser.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = productId })).ShouldBe(4m);
        (await app.ListAsync<decimal, decimal>(
            "SELECT quantity_change, quantity_after FROM pos.stock_movements WHERE product_id = @id ORDER BY seq", new { id = productId }))
            .ShouldBe([(10m, 10m), (-6m, 4m)]);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'stock.adjusted'")).ShouldBe(2);
        await using var scope = host.Services.Scope();
        (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_concurrent_initial_stocks_admit_exactly_one()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var productId = await host.CreateProductAsync("Honey jar");

        var results = await RunWhileRowIsLockedAsync(db, productId,
            () => host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.InitialStock, 5m, 2m, null)),
            () => host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.InitialStock, 7m, 3m, null)));

        results.Count(result => result.IsSuccess).ShouldBe(1);
        results.Single(result => result.IsFailure).Error!.Code.ShouldBe(InventoryErrors.InitialStockNotAllowed);

        await using var app = await db.OpenAppAsync();
        var winner = results.Single(result => result.IsSuccess).Value;
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.stock_movements WHERE product_id = @id", new { id = productId })).ShouldBe(1);
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = productId }))
            .ShouldBe(winner.QuantityAfter);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'product.cost_changed'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_product_edit_waits_for_a_stock_posting_holding_the_row_lock_and_then_succeeds()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var productId = await host.CreateProductAsync("Coffee beans", price: 10m);
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 4m, unitCost: 5m);

        // The holder behaves like a costed posting in flight: it holds the row lock AND rewrites the product (its xmin
        // changes). An edit that loaded the product before taking the lock would fail with a concurrency conflict.
        await using var owner = await db.OpenOwnerAsync();
        await using var holder = await owner.BeginTransactionAsync(Ct);
        await owner.ExecAsync("SELECT 1 FROM pos.inventory_items WHERE product_id = @id FOR UPDATE", new { id = productId });
        await owner.ExecAsync("UPDATE pos.products SET average_cost = 6, updated_at = now() WHERE id = @id", new { id = productId });

        var edit = Task.Run(() => host.SendAsync(new ChangeProductPriceCommand(productId, 12.5m)), Ct);
        var adjust = Task.Run(() => host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.Increase, 1m, null, "found")), Ct);
        await db.WaitForLockWaitersAsync(2, edit, adjust);
        await holder.CommitAsync(Ct);

        var editResult = await edit.WaitAsync(CompletionLimit, Ct);
        editResult.IsSuccess.ShouldBeTrue(editResult.Error?.ToString());
        var adjustResult = await adjust.WaitAsync(CompletionLimit, Ct);
        adjustResult.IsSuccess.ShouldBeTrue(adjustResult.Error?.ToString());

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT sale_price || ':' || average_cost FROM pos.products WHERE id = @id", new { id = productId }))
            .ShouldBe("12.5000:6.0000", "the edit saw the holder's committed product row");
        (await app.ScalarAsync<decimal>(
            "SELECT unit_cost FROM pos.stock_movements WHERE product_id = @id ORDER BY seq DESC LIMIT 1", new { id = productId }))
            .ShouldBe(6m, "the adjustment loaded the product after the lock");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'product.price_changed'")).ShouldBe(1);
    }

    /// <summary>
    /// Locks the product's inventory row on an owner transaction, starts the commands, waits until all
    /// sessions (one per command) are blocked on it, releases it, and returns every command's result.
    /// </summary>
    private static async Task<Result<T>[]> RunWhileRowIsLockedAsync<T>(
        TestDatabase db, Guid productId, params Func<Task<Result<T>>>[] starts)
    {
        await using var owner = await db.OpenOwnerAsync();
        await using var holder = await owner.BeginTransactionAsync(Ct);
        await owner.ExecAsync("SELECT 1 FROM pos.inventory_items WHERE product_id = @id FOR UPDATE", new { id = productId });

        var commands = starts.Select(start => Task.Run(start, Ct)).ToArray();
        await db.WaitForLockWaitersAsync(commands.Length, commands);
        await holder.CommitAsync(Ct);
        return await Task.WhenAll(commands).WaitAsync(CompletionLimit, Ct);
    }
}
