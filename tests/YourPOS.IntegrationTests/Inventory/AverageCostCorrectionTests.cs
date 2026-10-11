using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Inventory;

/// <summary>
/// U14: CorrectAverageCostCommand is Owner-only with step-up, changes <c>products.average_cost</c> and audits it, and
/// changes NO historical cost (sale_items.unit_cost, stock_movements.unit_cost) and writes no movement.
/// </summary>
public sealed class AverageCostCorrectionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_correction_changes_only_the_current_average_and_is_audited_with_the_approver()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        var owner = await host.SignInAsNewAsync(SystemRole.Owner);
        var productId = await host.CreateProductAsync("Olive oil 1L", price: 9m);
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 10m, unitCost: 2m);
        await host.Services.OpenSessionAsync(owner.Id);
        await SaleScenario.CompleteAsync(host.Services, owner.Id, [new SaleLine(productId, 3m)]);
        await host.AdjustAsync(productId, StockAdjustmentKind.Damage, 1m, reason: "leaking");

        var history = await HistoryAsync(db);
        history.ShouldContain(row => row.EndsWith(":SALE:-3.000:2.0000", StringComparison.Ordinal));
        history.ShouldContain(row => row.EndsWith(":ITEM:2.0000", StringComparison.Ordinal));

        var withoutStepUp = await host.SendAsync(new CorrectAverageCostCommand(productId, 3.5m, "supplier invoice error"));
        withoutStepUp.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        withoutStepUp.Error.Code.ShouldBe(ErrorCodes.StepUpRequired);

        var grant = host.GrantStepUp<CorrectAverageCostCommand>(PermissionCodes.InventoryCostCorrect);
        var corrected = await host.SendOkAsync(new CorrectAverageCostCommand(productId, 3.5m, "  supplier invoice error ", grant));
        corrected.ShouldBe(new AverageCostCorrection(productId, 2m, 3.5m, 6m));

        (await HistoryAsync(db)).ShouldBe(history, "no movement added and no historical unit cost changed");
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT average_cost FROM pos.products WHERE id = @id", new { id = productId })).ShouldBe(3.5m);
        (await app.ListAsync<string>("""
            SELECT (user_id = @owner)::text || ':' || (approver_user_id = @owner)::text || ':' || entity_type || ':' || entity_id::text || ':'
                   || (metadata->>'productId') || ':' || trim_scale((metadata->>'oldAverageCost')::numeric) || ':' || trim_scale((metadata->>'newAverageCost')::numeric)
                   || ':' || trim_scale((metadata->>'quantityOnHand')::numeric) || ':' || (metadata->>'reason')
            FROM pos.audit_logs WHERE event_type = 'product.cost_corrected'
            """, new { owner = owner.Id })).ShouldBe([$"true:true:Product:{productId}:{productId}:2:3.5:6:supplier invoice error"]);
        (await app.ListAsync<string>("""
            SELECT DISTINCT k FROM pos.audit_logs a, jsonb_object_keys(a.metadata) k WHERE a.event_type = 'product.cost_corrected' ORDER BY k
            """)).ShouldBe(["newAverageCost", "oldAverageCost", "productId", "quantityOnHand", "reason"]);

        // The grant was single use; the next posting is valued at the NEW average.
        (await host.SendAsync(new CorrectAverageCostCommand(productId, 4m, "again", grant))).Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        await host.AdjustAsync(productId, StockAdjustmentKind.Damage, 1m, reason: "dropped");
        (await app.ScalarAsync<decimal>(
            "SELECT unit_cost FROM pos.stock_movements WHERE product_id = @id ORDER BY seq DESC LIMIT 1", new { id = productId })).ShouldBe(3.5m);
    }

    [Theory]
    [InlineData(SystemRole.Manager)]
    [InlineData(SystemRole.Cashier)]
    public async Task Non_owners_are_forbidden_and_the_denial_is_audited(SystemRole role)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        var productId = await host.CreateProductAsync("Vinegar");
        await host.AdjustAsync(productId, StockAdjustmentKind.InitialStock, 2m, unitCost: 1m);
        var user = await host.SignInAsNewAsync(role);
        var grant = host.GrantStepUp<CorrectAverageCostCommand>(PermissionCodes.InventoryCostCorrect); // a step-up never substitutes for the permission

        var result = await host.SendAsync(new CorrectAverageCostCommand(productId, 5m, "not allowed", grant));

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.Forbidden);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<decimal>("SELECT average_cost FROM pos.products WHERE id = @id", new { id = productId })).ShouldBe(1m);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'product.cost_corrected'")).ShouldBe(0);
        (await app.ListAsync<string>("""
            SELECT (metadata->>'permission') || ':' || (metadata->>'command') || ':' || outcome
            FROM pos.audit_logs WHERE event_type = 'permission.denied' AND user_id = @user
            """, new { user = user.Id })).ShouldBe(["inventory.cost.correct:CorrectAverageCostCommand:DENIED"]);
    }

    /// <summary>Every movement's and every sale line's cost, in order: the immutable history.</summary>
    private static async Task<string[]> HistoryAsync(TestDatabase db)
    {
        await using var owner = await db.OpenOwnerAsync();
        var movements = await owner.ListAsync<string>(
            "SELECT id::text || ':' || movement_type || ':' || quantity_change || ':' || unit_cost FROM pos.stock_movements ORDER BY seq");
        var saleItems = await owner.ListAsync<string>("SELECT id::text || ':ITEM:' || unit_cost FROM pos.sale_items ORDER BY id");
        return [.. movements, .. saleItems];
    }
}
