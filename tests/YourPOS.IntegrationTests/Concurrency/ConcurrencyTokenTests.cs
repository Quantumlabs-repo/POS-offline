using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Common;
using YourPOS.Domain.Common;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Concurrency;

/// <summary>Optimistic concurrency on <c>xmin</c> (DATABASE.md §2.7): a lost update becomes a Conflict.</summary>
public sealed class ConcurrencyTokenTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_product_edits_conflict_on_xmin()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Tea", 2m);

        await using var first = services.Scope();
        await using var second = services.Scope();
        var a = (await first.Products.GetAsync(product.Id, Ct))!;
        var b = (await second.Products.GetAsync(product.Id, Ct))!;

        a.ChangeSalePrice(new Money(3m), services.Now());
        await first.UnitOfWork.SaveChangesAsync(Ct);

        b.Rename("Green tea", services.Now());
        var exception = await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.UnitOfWork.SaveChangesAsync(Ct));
        Sql.Translate(exception).ShouldBe(Error.Create(ErrorCategory.Conflict, ErrorCodes.ConcurrencyConflict));

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT name || ':' || sale_price FROM pos.products WHERE id = @id", new { id = product.Id }))
            .ShouldBe("Tea:3.0000");
    }

    [Fact]
    public async Task Concurrent_inventory_cache_writes_conflict_on_xmin()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Rice", 2m);

        // Loaded WITHOUT the D2 row lock (a bug the lock normally prevents): the token still catches the lost update.
        await using var first = services.Scope();
        await using var second = services.Scope();
        var a = (await first.Context.InventoryItems.SingleAsync(item => item.ProductId == product.Id, Ct))!;
        var b = (await second.Context.InventoryItems.SingleAsync(item => item.ProductId == product.Id, Ct))!;

        a.RebuildCache(new Quantity(5m), services.Now());
        await first.UnitOfWork.SaveChangesAsync(Ct);

        b.RebuildCache(new Quantity(7m), services.Now());
        var exception = await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.UnitOfWork.SaveChangesAsync(Ct));
        Sql.Translate(exception).Code.ShouldBe(ErrorCodes.ConcurrencyConflict);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = product.Id })).ShouldBe(5m);
    }

    [Fact]
    public async Task Rows_locked_with_FOR_UPDATE_carry_a_current_token()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Salt", 1m);

        for (var round = 1; round <= 3; round++)
        {
            await using var scope = services.Scope();
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var item = (await scope.Inventory.GetForUpdateAsync([product.Id], Ct)).Single();
            item.RebuildCache(new Quantity(round), services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = product.Id })).ShouldBe(3m);
    }
}
