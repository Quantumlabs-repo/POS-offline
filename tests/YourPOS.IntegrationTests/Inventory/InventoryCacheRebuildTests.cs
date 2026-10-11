using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// R12 / DATABASE.md §7.4: RebuildInventoryCacheCommand resets only the products whose cache disagrees with the ledger,
/// writes no movement, keeps the average cost, and audits one <c>inventory.cache_rebuilt</c> row per changed product.
/// </summary>
public sealed class InventoryCacheRebuildTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rebuild_resets_only_the_tampered_product_from_the_ledger()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        var owner = await host.SignInAsNewAsync(SystemRole.Owner);
        var tampered = await host.CreateProductAsync("Flour 5kg");
        var intact = await host.CreateProductAsync("Salt 1kg");
        await host.AdjustAsync(tampered, StockAdjustmentKind.InitialStock, 10m, unitCost: 4m);
        await host.AdjustAsync(tampered, StockAdjustmentKind.Damage, 2m, reason: "wet");
        await host.AdjustAsync(intact, StockAdjustmentKind.InitialStock, 7m, unitCost: 1m);

        await using (var ownerConnection = await db.OpenOwnerAsync())
        {
            await ownerConnection.ExecAsync("UPDATE pos.inventory_items SET quantity_on_hand = 99 WHERE product_id = @id", new { id = tampered });
        }

        await using (var scope = host.Services.Scope())
        {
            (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).Select(row => row.ProductId).ShouldBe([tampered]);
        }

        var movementsBefore = await CountAsync(db, "SELECT count(*) FROM pos.stock_movements");
        (await host.SendAsync(new RebuildInventoryCacheCommand())).Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);

        var grant = host.GrantStepUp<RebuildInventoryCacheCommand>(PermissionCodes.InventoryReconcile);
        var rebuilt = await host.SendOkAsync(new RebuildInventoryCacheCommand(null, grant));

        rebuilt.ShouldBe([new InventoryCacheRebuild(tampered, 99m, 8m)]);
        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>(
            "SELECT product_id::text || '=' || quantity_on_hand FROM pos.inventory_items ORDER BY quantity_on_hand"))
            .ShouldBe([$"{intact}=7.000", $"{tampered}=8.000"]);
        (await CountAsync(db, "SELECT count(*) FROM pos.stock_movements")).ShouldBe(movementsBefore, "a rebuild writes no movement");
        (await app.ListAsync<decimal>("SELECT average_cost FROM pos.products ORDER BY average_cost")).ShouldBe([1m, 4m]);
        (await app.ListAsync<string>("""
            SELECT (user_id = @owner)::text || ':' || entity_type || ':' || entity_id::text || ':' || (metadata->>'productId') || ':'
                   || trim_scale((metadata->>'oldQuantity')::numeric) || ':' || trim_scale((metadata->>'newQuantity')::numeric)
            FROM pos.audit_logs WHERE event_type = 'inventory.cache_rebuilt'
            """, new { owner = owner.Id })).ShouldBe([$"true:Product:{tampered}:{tampered}:99:8"]);

        await using (var scope = host.Services.Scope())
        {
            (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
        }

        // Nothing left to repair: a second rebuild changes and audits nothing.
        var second = host.GrantStepUp<RebuildInventoryCacheCommand>(PermissionCodes.InventoryReconcile);
        (await host.SendOkAsync(new RebuildInventoryCacheCommand(null, second))).ShouldBeEmpty();
        (await CountAsync(db, "SELECT count(*) FROM pos.audit_logs WHERE event_type = 'inventory.cache_rebuilt'")).ShouldBe(1);
    }

    private static async Task<long> CountAsync(TestDatabase db, string sql)
    {
        await using var owner = await db.OpenOwnerAsync();
        return await owner.ScalarAsync<long>(sql);
    }
}
