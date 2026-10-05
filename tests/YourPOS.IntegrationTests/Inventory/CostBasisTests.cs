using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Purchasing;
using YourPOS.Domain.Returns;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// Persistence of the cost basis (U7, DATABASE.md §3.1–§3.3, §7): purchase movements store their unit cost exactly in
/// numeric(19,4); the moving weighted-average cost persists exactly on the product; a sale line snapshots the cost
/// it was sold at, which later cost changes never touch; and a return line reaches that stored cost through its
/// <c>sale_item_id</c>. The averaging rule itself (WeightedAverageCostPolicy) is a Phase 5/6 service: here the test
/// computes the expected average from the ledger and writes it the way the app role can, to prove the storage.
/// </summary>
public sealed class CostBasisTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Weighted_average_cost_and_cost_snapshots_persist_exactly()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        var supplier = await services.AddSupplierAsync("Supplier");
        var product = await services.AddProductAsync("Coffee", 20m);
        var session = await services.OpenSessionAsync(owner.Id);

        // Receive 10 @ $10 and 10 @ $14 through Purchase.Receive + InventoryItem.Apply under the row lock.
        await ReceiveAsync(services, supplier.Id, owner.Id, product.Id, 10m, 10m);
        await ReceiveAsync(services, supplier.Id, owner.Id, product.Id, 10m, 14m);

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("""
            SELECT quantity_change::text || '@' || unit_cost::text || '→' || quantity_after::text
            FROM pos.stock_movements WHERE product_id = @p ORDER BY seq
            """, new { p = product.Id })).ShouldBe(["10.000@10.0000→10.000", "10.000@14.0000→20.000"]);
        (await app.ListAsync<string>("SELECT unit_cost::text || '/' || line_total::text FROM pos.purchase_items ORDER BY unit_cost"))
            .ShouldBe(["10.0000/100.0000", "14.0000/140.0000"]);

        // (10 × 10 + 10 × 14) / 20 = 12, computed from the stored ledger in exact numeric arithmetic.
        var average = await app.ScalarAsync<decimal>("""
            SELECT round(sum(quantity_change * unit_cost) / sum(quantity_change), 4)
            FROM pos.stock_movements WHERE product_id = @p AND movement_type = 'PURCHASE'
            """, new { p = product.Id });
        average.ShouldBe(12m);
        await app.ExecAsync("UPDATE pos.products SET average_cost = @average WHERE id = @p", new { average, p = product.Id });

        await using (var scope = services.Scope())
        {
            var stored = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
            stored.AverageCost.ShouldBe(new Money(12m));
        }

        (await app.ScalarAsync<string>("SELECT average_cost::text FROM pos.products WHERE id = @p", new { p = product.Id })).ShouldBe("12.0000");
        (await app.ScalarAsync<string>("SELECT quantity_on_hand::text FROM pos.inventory_items WHERE product_id = @p", new { p = product.Id })).ShouldBe("20.000");

        // numeric(19,4) holds four places exactly and never drifts like a float would.
        await app.ExecAsync("UPDATE pos.products SET average_cost = 12.3457 WHERE id = @p", new { p = product.Id });
        (await app.ScalarAsync<decimal>("SELECT average_cost FROM pos.products WHERE id = @p", new { p = product.Id })).ShouldBe(12.3457m);
        await app.ExecAsync("UPDATE pos.products SET average_cost = @average WHERE id = @p", new { average, p = product.Id });

        // The sale snapshots the cost basis at completion (sale_items.unit_cost and the SALE movement).
        var sale = await SaleScenario.CompleteAsync(services, owner.Id, [new SaleLine(product.Id, 2m)]);
        var saleItem = sale.Items.Single();
        saleItem.UnitCost.ShouldBe(new Money(12m));

        // A later cost change does not rewrite history.
        await app.ExecAsync("UPDATE pos.products SET average_cost = 15 WHERE id = @p", new { p = product.Id });
        (await app.ScalarAsync<string>("SELECT unit_cost::text FROM pos.sale_items WHERE id = @id", new { id = saleItem.Id })).ShouldBe("12.0000");
        (await app.ScalarAsync<string>("SELECT unit_cost::text FROM pos.stock_movements WHERE sale_item_id = @id", new { id = saleItem.Id })).ShouldBe("12.0000");

        // A return line references the original sale item; its cost basis is the stored snapshot, not today's average.
        var returnItemId = await ReturnOneAsync(services, sale.Id, session.Id, owner.Id, saleItem.Id, product.Id, saleItem.UnitCost);
        (await app.ScalarAsync<string>("""
            SELECT si.unit_cost::text || '|' || m.unit_cost::text || '|' || p.average_cost::text
            FROM pos.return_items ri
            JOIN pos.sale_items si ON si.id = ri.sale_item_id
            JOIN pos.stock_movements m ON m.return_item_id = ri.id
            JOIN pos.products p ON p.id = ri.product_id
            WHERE ri.id = @id
            """, new { id = returnItemId })).ShouldBe("12.0000|12.0000|15.0000");
        (await app.ScalarAsync<string>("SELECT quantity_on_hand::text FROM pos.inventory_items WHERE product_id = @p", new { p = product.Id })).ShouldBe("19.000");

        await using var scopeAfter = services.Scope();
        (await scopeAfter.Integrity.RunAsync(Ct)).IsClean.ShouldBeTrue();
    }

    [Fact]
    public async Task A_return_line_must_reference_an_existing_sale_item()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);

        var exception = await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => ReturnOneAsync(
            services, sale.Id, store.Session.Id, store.Owner.Id, Guid.CreateVersion7(), store.ProductA.Id, Money.Zero, restock: false));
        var postgresError = exception.InnerException.ShouldBeOfType<Npgsql.PostgresException>();
        postgresError.SqlState.ShouldBe(Npgsql.PostgresErrorCodes.ForeignKeyViolation);
        postgresError.ConstraintName.ShouldBe("fk_return_items_sale_items_sale_item_id");

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.returns")).ShouldBe(0, "the failed return left nothing behind");
    }

    private static async Task ReceiveAsync(IServiceProvider services, Guid supplierId, Guid userId, Guid productId, decimal quantity, decimal unitCost)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var item = (await scope.Inventory.GetForUpdateAsync([productId], Ct)).Single();
        var number = await scope.Numbers.NextAsync(DocumentKind.Purchase, Ct);
        var now = services.Now();
        var purchase = Purchase.Receive(number, supplierId, $"INV-{number}", null,
            [new PurchaseLineSpec(1, productId, new Quantity(quantity), new Money(unitCost), new Money(quantity * unitCost))],
            userId, null, DateOnly.FromDateTime(now.UtcDateTime), now).Value;
        scope.Context.Purchases.Add(purchase);
        var line = purchase.Items.Single();
        scope.Inventory.AddMovement(item.Apply(StockMovementType.Purchase, line.Quantity, line.UnitCost,
            StockMovementSource.ForPurchaseItem(line.Id), userId, null, false, now).Value);
        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
    }

    private static async Task<Guid> ReturnOneAsync(
        IServiceProvider services, Guid saleId, Guid sessionId, Guid userId, Guid saleItemId, Guid productId, Money costBasis, bool restock = true)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var item = (await scope.Inventory.GetForUpdateAsync([productId], Ct)).Single();
        var number = await scope.Numbers.NextAsync(DocumentKind.Return, Ct);
        var now = services.Now();
        var result = Return.Create(number, saleId, sessionId, userId, "Damaged box", RefundMethod.Cash,
            [new ReturnLineSpec(1, saleItemId, productId, new Quantity(1m), new Money(5m), Money.Zero, restock)],
            DateOnly.FromDateTime(now.UtcDateTime), now).Value;
        scope.Context.Returns.Add(result);
        var line = result.Items.Single();
        if (restock)
        {
            scope.Inventory.AddMovement(item.Apply(StockMovementType.Return, line.Quantity, costBasis,
                StockMovementSource.ForReturnItem(line.Id), userId, null, false, now).Value);
        }

        await scope.UnitOfWork.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return line.Id;
    }
}
