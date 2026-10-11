using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.Catalog;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;
using Microsoft.Extensions.DependencyInjection;

namespace YourPOS.Application.Tests.Inventory;

/// <summary>CorrectAverageCostCommand (U14) and RebuildInventoryCacheCommand (R12, P5-6) as a stepped-up Owner.</summary>
public sealed class CostAndCacheCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- CorrectAverageCost ----

    [Fact]
    public async Task CorrectAverageCost_SetsTheAverage_AuditsTheU14Metadata_AndPostsNoMovement()
    {
        await using var harness = Owner(out var ownerId);
        var (product, item) = harness.SeedProduct(onHand: 6m, averageCost: 4m, hasMovements: true);
        var grant1 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);

        var result = await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(product.Id, 5.5m, "  invoice typo  ", GrantId: grant1), Ct);

        result.Value.ShouldBe(new AverageCostCorrection(product.Id, 4m, 5.5m, 6m));
        product.AverageCost.Amount.ShouldBe(5.5m);
        item.QuantityOnHand.Value.ShouldBe(6m);
        harness.Inventory.Movements.ShouldBeEmpty();
        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.ProductCostCorrected);
        audit.EntityType.ShouldBe(AuditEntityTypes.Product);
        audit.EntityId.ShouldBe(product.Id.ToString());
        audit.ApproverUserId.ShouldBe(ownerId);
        audit.Metadata.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(["newAverageCost", "oldAverageCost", "productId", "quantityOnHand", "reason"]);
        audit.Metadata["productId"].ShouldBe(product.Id);
        audit.Metadata["oldAverageCost"].ShouldBe(4m);
        audit.Metadata["newAverageCost"].ShouldBe(5.5m);
        audit.Metadata["quantityOnHand"].ShouldBe(6m);
        audit.Metadata["reason"].ShouldBe("invoice typo");
    }

    [Theory]
    [InlineData(12.34565, 12.3457)]
    [InlineData(12.34564, 12.3456)]
    [InlineData(0.00005, 0.0001)]
    public async Task CorrectAverageCost_RoundsToFourPlaces_AwayFromZero(double requested, double expected)
    {
        await using var harness = Owner(out var ownerId);
        var (product, _) = harness.SeedProduct(onHand: 1m, averageCost: 4m, hasMovements: true);
        var grant1 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);

        var result = await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(product.Id, (decimal)requested, "rounding", GrantId: grant1), Ct);

        result.Value.NewAverageCost.ShouldBe((decimal)expected);
        product.AverageCost.Amount.ShouldBe((decimal)expected);
    }

    [Fact]
    public async Task CorrectAverageCost_ToTheSameRoundedValue_IsCostUnchanged()
    {
        await using var harness = Owner(out var ownerId);
        var (product, _) = harness.SeedProduct(onHand: 1m, averageCost: 4m, hasMovements: true);
        var grant1 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);

        var result = await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(product.Id, 4.00004m, "same", GrantId: grant1), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Error.Code.ShouldBe(InventoryErrors.CostUnchanged);
        harness.AuditTrail.Entries.ShouldBeEmpty();
        harness.UnitOfWork.Events.ShouldNotContain("Commit");
    }

    [Fact]
    public async Task CorrectAverageCost_MissingProductOrStockRow_Fails()
    {
        await using var harness = Owner(out var ownerId);
        var orphan = CatalogTestData.Product(averageCost: 1m);
        harness.Products.Seed(orphan);

        var grant1 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);
        var missing = await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(Guid.CreateVersion7(), 2m, "fix", GrantId: grant1), Ct);
        var grant2 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);
        var noRow = await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(orphan.Id, 2m, "fix", GrantId: grant2), Ct);

        missing.Error!.Code.ShouldBe(CatalogErrors.ProductNotFound);
        missing.Error.Category.ShouldBe(ErrorCategory.NotFound);
        noRow.Error!.Code.ShouldBe(InventoryErrors.StockRecordMissing);
        orphan.AverageCost.Amount.ShouldBe(1m);
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task CorrectAverageCost_LocksTheInventoryRow_BeforeLoadingTheProduct()
    {
        await using var harness = Owner(out var ownerId);
        var (product, _) = harness.SeedProduct(onHand: 1m, averageCost: 4m, hasMovements: true);
        var grant1 = harness.GrantStepUp<CorrectAverageCostCommand>(ownerId, PermissionCodes.InventoryCostCorrect);

        (await harness.Dispatcher.SendAsync(new CorrectAverageCostCommand(product.Id, 3m, "fix", GrantId: grant1), Ct)).IsSuccess.ShouldBeTrue();

        ProductCommandTests.AssertLockedBeforeLoad(harness, product.Id, nameof(CorrectAverageCostCommand));
    }

    // ---- RebuildInventoryCache ----

    [Fact]
    public async Task Rebuild_ChangesOnlyMismatchingProducts_OneAuditEach_NoMovement_AverageUnchanged()
    {
        await using var harness = Owner(out var ownerId);
        var (drifted, driftedItem) = harness.SeedProduct(onHand: 10m, averageCost: 4m, hasMovements: true);
        var (consistent, consistentItem) = harness.SeedProduct(onHand: 5m, averageCost: 2m, hasMovements: true);
        var (unmoved, unmovedItem) = harness.SeedProduct(onHand: 3m, hasMovements: false);
        harness.Inventory.Ledger[drifted.Id] = 8m;
        harness.Inventory.Ledger[consistent.Id] = 5m;
        var grant1 = harness.GrantStepUp<RebuildInventoryCacheCommand>(ownerId, PermissionCodes.InventoryReconcile);

        var result = await harness.Dispatcher.SendAsync(
            new RebuildInventoryCacheCommand([drifted.Id, consistent.Id, unmoved.Id, drifted.Id], GrantId: grant1), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        var expected = new[]
        {
            new InventoryCacheRebuild(drifted.Id, 10m, 8m),
            new InventoryCacheRebuild(unmoved.Id, 3m, 0m),
        }.OrderBy(row => row.ProductId).ToList();
        result.Value.ShouldBe(expected);
        driftedItem.QuantityOnHand.Value.ShouldBe(8m);
        consistentItem.QuantityOnHand.Value.ShouldBe(5m);
        unmovedItem.QuantityOnHand.Value.ShouldBe(0m);
        drifted.AverageCost.Amount.ShouldBe(4m);
        harness.Inventory.Movements.ShouldBeEmpty();

        var audits = harness.AuditTrail.Entries;
        audits.Count.ShouldBe(2);
        audits.ShouldAllBe(entry => entry.EventType == StockAuditEvents.InventoryCacheRebuilt && entry.EntityType == AuditEntityTypes.Product);
        var driftedAudit = audits.Single(entry => entry.EntityId == drifted.Id.ToString());
        driftedAudit.Metadata["productId"].ShouldBe(drifted.Id);
        driftedAudit.Metadata["oldQuantity"].ShouldBe(10m);
        driftedAudit.Metadata["newQuantity"].ShouldBe(8m);
        driftedAudit.ApproverUserId.ShouldBe(ownerId);
    }

    [Fact]
    public async Task Rebuild_WithoutIds_UsesTheIntegrityCheckCandidates_AndRecomputesUnderTheLock()
    {
        await using var harness = Owner(out var ownerId);
        var (drifted, driftedItem) = harness.SeedProduct(onHand: 10m, hasMovements: true);
        var (healed, healedItem) = harness.SeedProduct(onHand: 4m, hasMovements: true);
        var (untouched, untouchedItem) = harness.SeedProduct(onHand: 9m, hasMovements: true);
        harness.Inventory.Ledger[drifted.Id] = 7m;
        harness.Inventory.Ledger[healed.Id] = 4m;
        harness.Inventory.Ledger[untouched.Id] = 1m;
        var integrity = harness.Services.GetRequiredService<FakeDatabaseIntegrityCheck>();
        integrity.InventoryDiscrepancies.Add(new InventoryDiscrepancy(drifted.Id, 10m, 7m, 7m));
        integrity.InventoryDiscrepancies.Add(new InventoryDiscrepancy(healed.Id, 3m, 4m, 4m));
        var grant1 = harness.GrantStepUp<RebuildInventoryCacheCommand>(ownerId, PermissionCodes.InventoryReconcile);

        var result = await harness.Dispatcher.SendAsync(new RebuildInventoryCacheCommand(GrantId: grant1), Ct);

        result.Value.ShouldBe([new InventoryCacheRebuild(drifted.Id, 10m, 7m)]);
        driftedItem.QuantityOnHand.Value.ShouldBe(7m);
        healedItem.QuantityOnHand.Value.ShouldBe(4m);
        untouchedItem.QuantityOnHand.Value.ShouldBe(9m, "only the integrity-check candidates are considered");
        harness.Inventory.LockedIds.Order().ShouldBe(new[] { drifted.Id, healed.Id }.Order());
        harness.AuditTrail.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Rebuild_WithNothingToDo_LocksNothing()
    {
        await using var harness = Owner(out var ownerId);
        var grant1 = harness.GrantStepUp<RebuildInventoryCacheCommand>(ownerId, PermissionCodes.InventoryReconcile);

        var result = await harness.Dispatcher.SendAsync(new RebuildInventoryCacheCommand(GrantId: grant1), Ct);

        result.Value.ShouldBeEmpty();
        harness.CatalogCalls.Calls.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
    }

    private static PipelineHarness Owner(out Guid ownerId)
    {
        var harness = PipelineHarness.Create();
        ownerId = harness.SignInAs(SystemRole.Owner);
        return harness;
    }
}
