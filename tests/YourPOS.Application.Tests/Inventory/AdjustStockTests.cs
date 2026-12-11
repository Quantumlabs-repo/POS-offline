using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.Catalog;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Tests.Inventory;

/// <summary>AdjustStockCommand (ARCHITECTURE §3.2, DATABASE.md §7.2, P5-5, P5-9, D3, U7) over the fakes via the real pipeline.</summary>
public sealed class AdjustStockTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(StockAdjustmentKind.Increase, 3, StockMovementType.Adjustment, 3)]
    [InlineData(StockAdjustmentKind.Decrease, 3, StockMovementType.Adjustment, -3)]
    [InlineData(StockAdjustmentKind.Damage, 2, StockMovementType.Damage, -2)]
    [InlineData(StockAdjustmentKind.CountedQuantity, 14, StockMovementType.Adjustment, 4)]
    [InlineData(StockAdjustmentKind.CountedQuantity, 7, StockMovementType.Adjustment, -3)]
    [InlineData(StockAdjustmentKind.CountedQuantity, 0, StockMovementType.Adjustment, -10)]
    [InlineData(StockAdjustmentKind.Decrease, 10, StockMovementType.Adjustment, -10)]
    public async Task Kind_MapsToMovementTypeAndSign_ValuedAtTheCurrentAverage(
        StockAdjustmentKind kind, int quantity, StockMovementType expectedType, int expectedChange)
    {
        await using var harness = Signed(out var userId);
        var (product, item) = harness.SeedProduct(onHand: 10m, averageCost: 4m, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, kind, quantity, null, "  shelf count  "), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        var movement = harness.Inventory.Movements.Single();
        movement.MovementType.ShouldBe(expectedType);
        movement.QuantityChange.Value.ShouldBe(expectedChange);
        movement.QuantityAfter.Value.ShouldBe(10m + expectedChange);
        movement.UnitCost.Amount.ShouldBe(4m);
        movement.Reason.ShouldBe("shelf count");
        movement.UserId.ShouldBe(userId);
        movement.OccurredAt.ShouldBe(harness.Clock.UtcNow);
        item.QuantityOnHand.Value.ShouldBe(10m + expectedChange);
        product.AverageCost.Amount.ShouldBe(4m);
        result.Value.ShouldBe(new StockAdjustmentResult(movement.Id, 10m, expectedChange, 10m + expectedChange));

        var audit = harness.AuditTrail.Entries.Single();
        audit.EventType.ShouldBe(StockAuditEvents.StockAdjusted);
        audit.EntityType.ShouldBe(AuditEntityTypes.StockMovement);
        audit.EntityId.ShouldBe(movement.Id.ToString());
        audit.Metadata["productId"].ShouldBe(product.Id);
        audit.Metadata["movementId"].ShouldBe(movement.Id);
        audit.Metadata["movementType"].ShouldBe(EnumCode.ToCode(expectedType));
        audit.Metadata["kind"].ShouldBe(kind.ToString());
        audit.Metadata["quantityChange"].ShouldBe((decimal)expectedChange);
        audit.Metadata["quantityBefore"].ShouldBe(10m);
        audit.Metadata["quantityAfter"].ShouldBe(10m + expectedChange);
        audit.Metadata["unitCost"].ShouldBe(4m);
        audit.Metadata["reason"].ShouldBe("shelf count");
        harness.UnitOfWork.Events.ShouldContain("Commit");
    }

    [Fact]
    public async Task CountedQuantity_EqualToStock_PostsNothing_AndWritesNoAudit()
    {
        await using var harness = Signed(out _);
        var (product, item) = harness.SeedProduct(onHand: 10m, averageCost: 4m, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.CountedQuantity, 10m, null, "count"), Ct);

        result.Value.ShouldBe(new StockAdjustmentResult(null, 10m, 0m, 10m));
        harness.Inventory.Movements.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
        item.QuantityOnHand.Value.ShouldBe(10m);
    }

    [Fact]
    public async Task InitialStock_SetsTheAverage_AndAuditsCostChangedWithInitialStockSource()
    {
        await using var harness = Signed(out _);
        var (product, item) = harness.SeedProduct();

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.InitialStock, 12m, 3.5m, null), Ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        var movement = harness.Inventory.Movements.Single();
        movement.MovementType.ShouldBe(StockMovementType.InitialStock);
        movement.QuantityChange.Value.ShouldBe(12m);
        movement.UnitCost.Amount.ShouldBe(3.5m);
        movement.Reason.ShouldBeNull();
        item.QuantityOnHand.Value.ShouldBe(12m);
        product.AverageCost.Amount.ShouldBe(3.5m);

        harness.AuditTrail.Entries.Select(entry => entry.EventType)
            .ShouldBe([StockAuditEvents.StockAdjusted, StockAuditEvents.ProductCostChanged]);
        var costChanged = harness.AuditTrail.OfType(StockAuditEvents.ProductCostChanged).Single();
        costChanged.EntityId.ShouldBe(product.Id.ToString());
        costChanged.Metadata["productId"].ShouldBe(product.Id);
        costChanged.Metadata["oldCost"].ShouldBe(0m);
        costChanged.Metadata["newCost"].ShouldBe(3.5m);
        costChanged.Metadata["source"].ShouldBe("initial_stock");
        costChanged.Metadata["sourceId"].ShouldBe(movement.Id);
    }

    [Fact]
    public async Task InitialStock_AtZeroCost_WritesNoCostChangedRow()
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct();

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.InitialStock, 5m, 0m, null), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.AuditTrail.Entries.Single().EventType.ShouldBe(StockAuditEvents.StockAdjusted);
    }

    [Fact]
    public async Task InitialStock_OnceTheProductHasMovements_IsRefused()
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct(hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.InitialStock, 5m, 2m, null), Ct);

        AssertFailure(result, ErrorCategory.BusinessRule, InventoryErrors.InitialStockNotAllowed);
        AssertNothingStaged(harness);
    }

    [Fact]
    public async Task InitialStock_Twice_SecondIsRefused()
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct();

        (await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.InitialStock, 5m, 2m, null), Ct)).IsSuccess.ShouldBeTrue();
        var second = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.InitialStock, 5m, 2m, null), Ct);

        AssertFailure(second, ErrorCategory.BusinessRule, InventoryErrors.InitialStockNotAllowed);
        harness.Inventory.Movements.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(StockAdjustmentKind.Decrease, 4)]
    [InlineData(StockAdjustmentKind.Damage, 3.5)]
    public async Task ReducingBelowZero_IsNegativeStockNotAllowed_AndStagesNothing(StockAdjustmentKind kind, double quantity)
    {
        await using var harness = Signed(out _);
        var (product, item) = harness.SeedProduct(onHand: 3m, averageCost: 4m, saleUnit: SaleUnit.Kg, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, kind, (decimal)quantity, null, "broken"), Ct);

        AssertFailure(result, ErrorCategory.BusinessRule, InventoryErrors.NegativeStockNotAllowed);
        result.Error!.Args!["quantityOnHand"].ShouldBe(3m);
        item.QuantityOnHand.Value.ShouldBe(3m);
        AssertNothingStaged(harness);
        harness.UnitOfWork.Events.ShouldContain("Rollback");
    }

    [Fact]
    public async Task Increase_OnAlreadyNegativeStock_IsAllowed()
    {
        await using var harness = Signed(out _);
        var (product, item) = harness.SeedProduct(onHand: -5m, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.Increase, 2m, null, "found"), Ct);

        result.IsSuccess.ShouldBeTrue();
        item.QuantityOnHand.Value.ShouldBe(-3m);
    }

    [Theory]
    [InlineData(StockAdjustmentKind.Increase, 1.5)]
    [InlineData(StockAdjustmentKind.Decrease, 0.5)]
    [InlineData(StockAdjustmentKind.Damage, 0.25)]
    [InlineData(StockAdjustmentKind.CountedQuantity, 7.5)]
    [InlineData(StockAdjustmentKind.InitialStock, 2.5)]
    public async Task EachProduct_TakesWholeQuantitiesOnly(StockAdjustmentKind kind, double quantity)
    {
        await using var harness = Signed(out _);
        var hasHistory = kind != StockAdjustmentKind.InitialStock;
        var (product, item) = harness.SeedProduct(onHand: hasHistory ? 10m : 0m, hasMovements: hasHistory);
        var unitCost = kind == StockAdjustmentKind.InitialStock ? 1m : (decimal?)null;
        var reason = hasHistory ? "count" : null;

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, kind, (decimal)quantity, unitCost, reason), Ct);

        AssertFailure(result, ErrorCategory.BusinessRule, InventoryErrors.QuantityMustBeIntegral);
        item.QuantityOnHand.Value.ShouldBe(hasHistory ? 10m : 0m);
        product.AverageCost.ShouldBe(Money.Zero);
        AssertNothingStaged(harness);
    }

    [Fact]
    public async Task WeighedProduct_AcceptsFractionalQuantities()
    {
        await using var harness = Signed(out _);
        var (product, item) = harness.SeedProduct(onHand: 2m, saleUnit: SaleUnit.Kg, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.Increase, 0.125m, null, "scale"), Ct);

        result.IsSuccess.ShouldBeTrue();
        item.QuantityOnHand.Value.ShouldBe(2.125m);
    }

    [Theory]
    [InlineData(StockAdjustmentKind.Increase, null, null, nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonRequired)]
    [InlineData(StockAdjustmentKind.Damage, null, "   ", nameof(AdjustStockCommand.Reason), InventoryErrors.ReasonRequired)]
    [InlineData(StockAdjustmentKind.Decrease, 2.0, "x", nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostNotAllowed)]
    [InlineData(StockAdjustmentKind.InitialStock, null, null, nameof(AdjustStockCommand.UnitCost), InventoryErrors.UnitCostRequired)]
    [InlineData(StockAdjustmentKind.InitialStock, -1.0, null, nameof(AdjustStockCommand.UnitCost), InventoryErrors.InvalidUnitCost)]
    public async Task UnitCostAndReasonRules_AreValidationFailures(
        StockAdjustmentKind kind, double? unitCost, string? reason, string field, string code)
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct();

        var result = await harness.Dispatcher.SendAsync(
            new AdjustStockCommand(product.Id, kind, 1m, unitCost is null ? null : (decimal)unitCost.Value, reason), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors![field].ShouldContain(code);
        harness.CatalogCalls.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task OverlongReason_IsReasonTooLong()
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct(onHand: 1m, hasMovements: true);

        var result = await harness.Dispatcher.SendAsync(
            new AdjustStockCommand(product.Id, StockAdjustmentKind.Increase, 1m, null, new string('r', StockMovement.ReasonMaxLength + 1)), Ct);

        result.Error!.FieldErrors![nameof(AdjustStockCommand.Reason)].ShouldBe([InventoryErrors.ReasonTooLong]);
    }

    [Fact]
    public async Task MissingProduct_IsNotFound_AndMissingStockRow_IsStockRecordMissing()
    {
        await using var harness = Signed(out _);
        var orphan = CatalogTestData.Product();
        harness.Products.Seed(orphan);

        var missing = await harness.Dispatcher.SendAsync(new AdjustStockCommand(Guid.CreateVersion7(), StockAdjustmentKind.Increase, 1m, null, "x"), Ct);
        var noRow = await harness.Dispatcher.SendAsync(new AdjustStockCommand(orphan.Id, StockAdjustmentKind.Increase, 1m, null, "x"), Ct);

        AssertFailure(missing, ErrorCategory.NotFound, CatalogErrors.ProductNotFound);
        AssertFailure(noRow, ErrorCategory.BusinessRule, InventoryErrors.StockRecordMissing);
        AssertNothingStaged(harness);
    }

    [Fact]
    public async Task LocksTheInventoryRow_BeforeLoadingTheProduct()
    {
        await using var harness = Signed(out _);
        var (product, _) = harness.SeedProduct(onHand: 1m, hasMovements: true);

        (await harness.Dispatcher.SendAsync(new AdjustStockCommand(product.Id, StockAdjustmentKind.Increase, 1m, null, "x"), Ct)).IsSuccess.ShouldBeTrue();

        ProductCommandTests.AssertLockedBeforeLoad(harness, product.Id, nameof(AdjustStockCommand));
    }

    private static PipelineHarness Signed(out Guid userId)
    {
        var harness = PipelineHarness.Create();
        userId = harness.SignInAs(SystemRole.Manager);
        return harness;
    }

    private static void AssertFailure(Result result, ErrorCategory category, string code)
    {
        result.IsFailure.ShouldBeTrue();
        result.Error!.Category.ShouldBe(category);
        result.Error.Code.ShouldBe(code);
    }

    private static void AssertNothingStaged(PipelineHarness harness)
    {
        harness.Inventory.Movements.ShouldBeEmpty();
        harness.AuditTrail.Entries.ShouldBeEmpty();
        harness.UnitOfWork.Events.ShouldNotContain("Commit");
    }
}
