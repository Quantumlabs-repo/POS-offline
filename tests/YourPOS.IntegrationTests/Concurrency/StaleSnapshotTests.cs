using Microsoft.EntityFrameworkCore;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Concurrency;

/// <summary>
/// Review B2: <c>SELECT … FOR UPDATE</c> through EF Core does not refresh an entity the scope already tracks (identity
/// resolution keeps the old instance). A command that read a row before taking the D2 lock must still get the locked,
/// current values, otherwise a stale <c>average_cost</c> would be copied into <c>sale_items.unit_cost</c>.
/// </summary>
public sealed class StaleSnapshotTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rows_read_before_the_lock_are_refreshed_by_the_locking_and_post_lock_reads()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 10m);
        var productId = store.ProductA.Id;

        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);

        // Read before locking (the programming slip the repositories must survive).
        var early = await scope.Context.InventoryItems.SingleAsync(item => item.ProductId == productId, Ct);
        var earlyProduct = (await scope.Products.GetAsync(productId, Ct)).ShouldNotBeNull();
        early.QuantityOnHand.ShouldBe(new Quantity(10m));
        earlyProduct.AverageCost.ShouldBe(Money.Zero);

        // Another command commits a stock adjustment and a cost change in between.
        await AdjustStockAsync(services, productId, store.Owner.Id, 5m);
        await using (var app = await db.OpenAppAsync())
        {
            await app.ExecAsync("UPDATE pos.products SET average_cost = 7.5 WHERE id = @id", new { id = productId });
        }

        var locked = (await scope.Inventory.GetForUpdateAsync([productId], Ct)).Single();
        locked.ShouldBeSameAs(early, "the caller's reference stays valid");
        locked.QuantityOnHand.ShouldBe(new Quantity(15m), "refreshed after the lock, not the pre-lock snapshot");

        var product = (await scope.Products.GetManyAsync([productId], Ct)).Single();
        product.ShouldBeSameAs(earlyProduct);
        product.AverageCost.ShouldBe(new Money(7.5m), "the cost a sale line would snapshot is the current one");

        // The refreshed row version also lets the locked row be saved (a stale xmin would be a concurrency failure).
        scope.Inventory.AddMovement(locked.Apply(StockMovementType.Adjustment, new Quantity(-1m), product.AverageCost, StockMovementSource.None,
            store.Owner.Id, "Count correction", false, services.Now()).Value);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);

        await using var check = await db.OpenAppAsync();
        (await check.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = productId }))
            .ShouldBe(14m);
        await using var integrity = services.Scope();
        (await integrity.Integrity.RunAsync(Ct)).IsClean.ShouldBeTrue();
    }

    [Fact]
    public async Task Taking_the_inventory_lock_refreshes_a_product_loaded_before_it()
    {
        // The lock itself refreshes the products of the locked rows, so even a handler that reuses the product instance
        // it loaded before the lock (instead of reading it again) snapshots the current average_cost.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 10m);
        var productId = store.ProductA.Id;

        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var early = (await scope.Products.GetAsync(productId, Ct)).ShouldNotBeNull();
        var other = (await scope.Products.GetAsync(store.ProductB.Id, Ct)).ShouldNotBeNull();
        early.AverageCost.ShouldBe(Money.Zero);

        await using (var app = await db.OpenAppAsync())
        {
            await app.ExecAsync("UPDATE pos.products SET average_cost = 4.2 WHERE id IN (@a, @b)", new { a = productId, b = store.ProductB.Id });
        }

        await scope.Inventory.GetForUpdateAsync([productId], Ct);

        early.AverageCost.ShouldBe(new Money(4.2m), "refreshed by the lock, without another product read");
        other.AverageCost.ShouldBe(Money.Zero, "products whose rows were not locked are left alone");
    }

    [Fact]
    public async Task A_stock_change_made_before_the_lock_is_refused_before_locking()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 10m);
        var productId = store.ProductA.Id;

        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var unlocked = await scope.Context.InventoryItems.SingleAsync(item => item.ProductId == productId, Ct);
        unlocked.Apply(StockMovementType.Adjustment, new Quantity(1m), Money.Zero, StockMovementSource.None, store.Owner.Id, "Found", false, services.Now())
            .IsSuccess.ShouldBeTrue();

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => scope.Inventory.GetForUpdateAsync([store.ProductB.Id, productId], Ct));
        exception.Message.ShouldContain(productId.ToString());

        // Nothing was locked: another command can still lock both rows immediately (NOWAIT).
        await using var probe = await db.OpenAppAsync();
        await using var probeTransaction = await probe.BeginTransactionAsync(Ct);
        (await probe.ScalarAsync<long>("SELECT count(*) FROM (SELECT 1 FROM pos.inventory_items FOR UPDATE NOWAIT) AS locked")).ShouldBe(2);
    }

    [Fact]
    public async Task A_product_with_a_pending_edit_is_returned_as_is_and_its_row_version_still_guards_the_save()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Tea", 3m);

        await using var scope = services.Scope();
        var edited = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
        edited.Rename("Green tea", services.Now());
        await using (var app = await db.OpenAppAsync())
        {
            await app.ExecAsync("UPDATE pos.products SET average_cost = 1.25 WHERE id = @id", new { id = product.Id });
        }

        // Refreshing would discard the command's own edit, so the instance comes back untouched...
        var again = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
        again.ShouldBeSameAs(edited);
        again.Name.ShouldBe("Green tea");

        // ...and the xmin token rejects saving it over the concurrent change (Conflict, DATABASE.md §2.7).
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
    }

    private static async Task AdjustStockAsync(IServiceProvider services, Guid productId, Guid userId, decimal quantity)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var item = (await scope.Inventory.GetForUpdateAsync([productId], Ct)).Single();
        scope.Inventory.AddMovement(item.Apply(StockMovementType.Adjustment, new Quantity(quantity), Money.Zero, StockMovementSource.None,
            userId, "Recount", false, services.Now()).Value);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
    }
}
