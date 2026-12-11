using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// AdjustStockCommand through the real dispatcher and PostgreSQL (ARCHITECTURE §3.2, DATABASE.md §7.2, P5-5, U7, D3):
/// every stock change writes exactly one ledger row with its cost basis, the cache reconciles, and failures leave nothing.
/// </summary>
public sealed class StockAdjustmentCommandTests(PostgresFixture postgres)
{
    private static readonly string[] StockAdjustedKeys =
        ["kind", "movementId", "movementType", "productId", "quantityAfter", "quantityBefore", "quantityChange", "reason", "unitCost"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_kind_posts_exactly_one_movement_with_its_cost_basis_and_the_ledger_reconciles()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.AddUserAsync(SystemRole.Owner);
        var manager = await host.SignInAsNewAsync(SystemRole.Manager);
        var productId = await host.CreateProductAsync("Rice 1kg", "RICE-1");

        (await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 10m, unitCost: 2m))
            .ShouldBe(new StockAdjustmentResult((await LastMovementIdAsync(db, productId)), 0m, 10m, 10m));
        await host.AdjustAsync(productId, StockAdjustmentKind.Increase, 5m, reason: "found in back room");
        await host.AdjustAsync(productId, StockAdjustmentKind.Decrease, 3m, reason: "miscount");
        await host.AdjustAsync(productId, StockAdjustmentKind.Damage, 2m, reason: "torn bags");
        var counted = await host.AdjustAsync(productId, StockAdjustmentKind.CountedQuantity, 7m, reason: "stock take");
        counted.QuantityBefore.ShouldBe(10m);
        counted.QuantityChange.ShouldBe(-3m);
        counted.QuantityAfter.ShouldBe(7m);

        // A count equal to the stock on hand posts nothing.
        var same = await host.AdjustAsync(productId, StockAdjustmentKind.CountedQuantity, 7m, reason: "stock take");
        same.ShouldBe(new StockAdjustmentResult(null, 7m, 0m, 7m));

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("""
            SELECT movement_type || ':' || quantity_change || ':' || quantity_after || ':' || unit_cost || ':' || coalesce(reason, '-')
                   || ':' || (user_id = @user)::text
            FROM pos.stock_movements WHERE product_id = @id ORDER BY seq
            """, new { id = productId, user = manager.Id })).ShouldBe([
            "INITIAL_STOCK:10.000:10.000:2.0000:-:true",
            "ADJUSTMENT:5.000:15.000:2.0000:found in back room:true",
            "ADJUSTMENT:-3.000:12.000:2.0000:miscount:true",
            "DAMAGE:-2.000:10.000:2.0000:torn bags:true",
            "ADJUSTMENT:-3.000:7.000:2.0000:stock take:true",
        ]);
        (await app.ScalarAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items WHERE product_id = @id", new { id = productId })).ShouldBe(7m);
        (await app.ScalarAsync<decimal>("SELECT average_cost FROM pos.products WHERE id = @id", new { id = productId })).ShouldBe(2m);

        // Audit: one stock.adjusted per movement, with the full metadata, by the manager.
        (await app.ScalarAsync<long>(
            "SELECT count(*) FROM pos.audit_logs WHERE event_type = 'stock.adjusted' AND user_id = @user AND metadata->>'productId' = @id",
            new { user = manager.Id, id = productId.ToString() })).ShouldBe(5);
        (await app.ListAsync<string>("""
            SELECT DISTINCT k FROM pos.audit_logs a, jsonb_object_keys(a.metadata) k WHERE a.event_type = 'stock.adjusted' ORDER BY k
            """)).ShouldBe(StockAdjustedKeys);
        (await app.ListAsync<string>("""
            SELECT metadata->>'kind' || ':' || trim_scale((metadata->>'quantityBefore')::numeric) || ':' || trim_scale((metadata->>'quantityChange')::numeric)
            FROM pos.audit_logs WHERE event_type = 'stock.adjusted' ORDER BY occurred_at, id
            """)).ShouldBe(["InitialStock:0:10", "Increase:10:5", "Decrease:15:-3", "Damage:12:-2", "CountedQuantity:10:-3"], ignoreOrder: true);

        // The initial stock set the average and wrote product.cost_changed (source initial_stock).
        var costChanged = await app.ListAsync<string>("""
            SELECT trim_scale((metadata->>'oldCost')::numeric) || '>' || trim_scale((metadata->>'newCost')::numeric) || ':' || (metadata->>'source') || ':'
                   || (metadata->>'sourceId' = (SELECT id::text FROM pos.stock_movements WHERE product_id = @id AND movement_type = 'INITIAL_STOCK'))::text
                   || ':' || entity_id::text
            FROM pos.audit_logs WHERE event_type = 'product.cost_changed'
            """, new { id = productId });
        costChanged.ShouldBe([$"0>2:initial_stock:true:{productId}"]);

        await using var scope = host.Services.Scope();
        (await scope.Integrity.FindInventoryDiscrepanciesAsync(Ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(StockAdjustmentKind.Decrease)]
    [InlineData(StockAdjustmentKind.Damage)]
    public async Task A_reduction_below_zero_fails_and_leaves_nothing_behind(StockAdjustmentKind kind)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        var productId = await host.CreateProductAsync("Sugar");
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 4m, unitCost: 1.5m);
        var before = await SnapshotAsync(db);

        var result = await host.SendAsync(new AdjustStockCommand(productId, kind, 5m, null, "too many"));

        result.IsFailure.ShouldBeTrue();
        result.Error!.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Error.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        (await SnapshotAsync(db)).ShouldBe(before, "no movement, no audit row, cache unchanged");
    }

    [Fact]
    public async Task Initial_stock_is_allowed_only_once()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        var productId = await host.CreateProductAsync("Tea");
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 4m, unitCost: 1.5m);
        var before = await SnapshotAsync(db);

        var second = await host.SendAsync(new AdjustStockCommand(productId, StockAdjustmentKind.InitialStock, 2m, 3m, null));

        second.Error!.Category.ShouldBe(ErrorCategory.BusinessRule);
        second.Error.Code.ShouldBe(InventoryErrors.InitialStockNotAllowed);
        (await SnapshotAsync(db)).ShouldBe(before);
    }

    private static async Task<Guid> LastMovementIdAsync(TestDatabase db, Guid productId)
    {
        await using var app = await db.OpenAppAsync();
        return await app.ScalarAsync<Guid>("SELECT id FROM pos.stock_movements WHERE product_id = @id ORDER BY seq DESC LIMIT 1", new { id = productId });
    }

    /// <summary>Movements, audit rows, cache and average cost as one comparable string.</summary>
    internal static async Task<string> SnapshotAsync(TestDatabase db)
    {
        await using var owner = await db.OpenOwnerAsync();
        return await owner.ScalarAsync<string>("""
            SELECT (SELECT count(*) FROM pos.stock_movements) || '|' || (SELECT count(*) FROM pos.audit_logs) || '|'
                || coalesce((SELECT string_agg(product_id::text || '=' || quantity_on_hand, ',' ORDER BY product_id) FROM pos.inventory_items), '') || '|'
                || coalesce((SELECT string_agg(id::text || '=' || average_cost, ',' ORDER BY id) FROM pos.products), '')
            """);
    }
}
