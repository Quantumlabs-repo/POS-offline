using YourPOS.Application.Inventory;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Tests.Inventory;

/// <summary>The shared posting path (P5-8, U7, DATABASE.md §7.5) over the fakes, without the pipeline.</summary>
public sealed class StockPostingSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.CreateVersion7();

    private readonly CatalogCallLog _log = new();
    private readonly FakeProductRepository _products;
    private readonly FakeInventoryRepository _inventory;
    private readonly RecordingAuditTrail _audit = new();

    public StockPostingSessionTests()
    {
        _products = new FakeProductRepository(_log);
        _inventory = new FakeInventoryRepository(_log);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LockAsync_LocksTheRows_ThenLoadsTheProducts()
    {
        var (a, _) = Seed(onHand: 1m);
        var (b, _) = Seed(onHand: 1m);

        var session = await LockAsync(b.Id, a.Id);

        _log.Calls.ShouldBe([CatalogCallLog.InventoryLock, CatalogCallLog.ProductGetMany]);
        _inventory.LockedIds.ShouldBe(new[] { a.Id, b.Id }.Order().ToList());
        session.Products.Keys.ShouldBe([a.Id, b.Id], ignoreOrder: true);
        session.Items.Keys.ShouldBe([a.Id, b.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task PurchaseLinesOfOneProduct_FoldSequentially_OwnerExample()
    {
        var (product, item) = Seed(onHand: 0m);
        var session = await LockAsync(product.Id);

        var first = session.Post(Purchase(product.Id, 10m, 10m), UserId, allowNegativeSale: false, Now);
        var second = session.Post(Purchase(product.Id, 10m, 14m), UserId, allowNegativeSale: false, Now);

        first.Value.CostChange.ShouldBe(new AverageCostChange(Money.Zero, new Money(10m)));
        second.Value.QuantityBefore.Value.ShouldBe(10m);
        second.Value.CostChange.ShouldBe(new AverageCostChange(new Money(10m), new Money(12m)));
        product.AverageCost.Amount.ShouldBe(12.0000m);
        item.QuantityOnHand.Value.ShouldBe(20m);
        _inventory.Movements.Select(movement => movement.UnitCost.Amount).ShouldBe([10m, 14m]);
        _inventory.Movements.ShouldAllBe(movement => movement.PurchaseItemId != null);
    }

    [Fact]
    public async Task StageCostChangeAudits_WritesOneRowPerProduct_FirstOldToLastNew_OrderedById()
    {
        var (a, _) = Seed(onHand: 0m);
        var (b, _) = Seed(onHand: 4m, averageCost: 3m);
        var (unchanged, _) = Seed(onHand: 2m, averageCost: 5m);
        var session = await LockAsync(a.Id, b.Id, unchanged.Id);
        var purchaseId = Guid.CreateVersion7();

        session.Post(Purchase(a.Id, 10m, 10m), UserId, false, Now).IsSuccess.ShouldBeTrue();
        session.Post(Purchase(b.Id, 4m, 5m), UserId, false, Now).IsSuccess.ShouldBeTrue();
        session.Post(Purchase(a.Id, 10m, 14m), UserId, false, Now).IsSuccess.ShouldBeTrue();
        session.Post(Purchase(unchanged.Id, 3m, 5m), UserId, false, Now).IsSuccess.ShouldBeTrue();

        var staged = session.StageCostChangeAudits("purchase", purchaseId);

        staged.ShouldBe(2);
        var rows = _audit.Entries;
        rows.Select(row => row.EntityId).ShouldBe(new[] { a.Id, b.Id }.Order().Select(id => id.ToString()).ToList());
        rows.ShouldAllBe(row => row.EventType == StockAuditEvents.ProductCostChanged && row.EntityType == AuditEntityTypes.Product);
        var rowA = rows.Single(row => row.EntityId == a.Id.ToString());
        rowA.Metadata["productId"].ShouldBe(a.Id);
        rowA.Metadata["oldCost"].ShouldBe(0m);
        rowA.Metadata["newCost"].ShouldBe(12m);
        rowA.Metadata["source"].ShouldBe("purchase");
        rowA.Metadata["sourceId"].ShouldBe(purchaseId);
        var rowB = rows.Single(row => row.EntityId == b.Id.ToString());
        rowB.Metadata["oldCost"].ShouldBe(3m);
        rowB.Metadata["newCost"].ShouldBe(4m);

        session.StageCostChangeAudits("purchase", purchaseId).ShouldBe(0, "the pending changes are cleared once staged");
    }

    [Fact]
    public async Task StageCostChangeAudits_NetZeroChange_WritesNothing()
    {
        var (product, _) = Seed(onHand: 10m, averageCost: 10m);
        var session = await LockAsync(product.Id);

        session.Post(Purchase(product.Id, 10m, 14m), UserId, false, Now).Value.CostChange.IsChanged.ShouldBeTrue();
        session.Post(Purchase(product.Id, 20m, 8m), UserId, false, Now).IsSuccess.ShouldBeTrue();

        product.AverageCost.Amount.ShouldBe(10m);
        session.StageCostChangeAudits("purchase", null).ShouldBe(0);
        _audit.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReturnAndInitialStock_AreCostedAndFold()
    {
        var (returned, _) = Seed(onHand: 10m, averageCost: 4m);
        var (opened, _) = Seed(onHand: 0m);
        var session = await LockAsync(returned.Id, opened.Id);

        var ret = session.Post(
            new StockPostingLine(returned.Id, StockMovementType.Return, new Quantity(2m), new Money(6m), StockMovementSource.ForReturnItem(Guid.CreateVersion7())),
            UserId, false, Now);
        var initial = session.Post(
            new StockPostingLine(opened.Id, StockMovementType.InitialStock, new Quantity(5m), new Money(2.5m), StockMovementSource.None),
            UserId, false, Now);

        ret.Value.Movement.UnitCost.Amount.ShouldBe(6m);
        returned.AverageCost.Amount.ShouldBe(4.3333m);
        initial.Value.Movement.UnitCost.Amount.ShouldBe(2.5m);
        opened.AverageCost.Amount.ShouldBe(2.5m);
    }

    [Theory]
    [InlineData(StockMovementType.Sale, -3)]
    [InlineData(StockMovementType.Adjustment, -3)]
    [InlineData(StockMovementType.Adjustment, 3)]
    [InlineData(StockMovementType.Damage, -3)]
    public async Task NonCostedTypes_UseTheCurrentAverage_AndLeaveItUnchanged(StockMovementType type, int change)
    {
        var (product, item) = Seed(onHand: 10m, averageCost: 4.1234m);
        var session = await LockAsync(product.Id);
        var source = type == StockMovementType.Sale ? StockMovementSource.ForSaleItem(Guid.CreateVersion7()) : StockMovementSource.None;

        var posted = session.Post(new StockPostingLine(product.Id, type, new Quantity(change), null, source, "reason"), UserId, false, Now);

        posted.IsSuccess.ShouldBeTrue();
        posted.Value.Movement.UnitCost.Amount.ShouldBe(4.1234m);
        posted.Value.Movement.MovementType.ShouldBe(type);
        posted.Value.CostChange.IsChanged.ShouldBeFalse();
        product.AverageCost.Amount.ShouldBe(4.1234m);
        item.QuantityOnHand.Value.ShouldBe(10m + change);
        _inventory.Movements.Single().ShouldBeSameAs(posted.Value.Movement);
        session.StageCostChangeAudits("sale", null).ShouldBe(0);
    }

    [Fact]
    public async Task Sale_BelowZero_FollowsTheAllowNegativeSaleSetting()
    {
        var (product, item) = Seed(onHand: 1m, averageCost: 2m);
        var session = await LockAsync(product.Id);
        StockPostingLine Sale() => new(product.Id, StockMovementType.Sale, new Quantity(-3m), null, StockMovementSource.ForSaleItem(Guid.CreateVersion7()));

        var refused = session.Post(Sale(), UserId, allowNegativeSale: false, Now);
        refused.Error!.Code.ShouldBe(InventoryErrors.NegativeStockNotAllowed);
        _inventory.Movements.ShouldBeEmpty();
        item.QuantityOnHand.Value.ShouldBe(1m);

        session.Post(Sale(), UserId, allowNegativeSale: true, Now).IsSuccess.ShouldBeTrue();
        item.QuantityOnHand.Value.ShouldBe(-2m);
    }

    [Fact]
    public async Task CostedPosting_WithoutUnitCost_Throws_AndNonCosted_WithUnitCost_Throws()
    {
        var (product, _) = Seed(onHand: 5m, averageCost: 1m);
        var session = await LockAsync(product.Id);

        Should.Throw<ArgumentException>(() => session.Post(
            new StockPostingLine(product.Id, StockMovementType.Purchase, new Quantity(1m), null, StockMovementSource.ForPurchaseItem(Guid.CreateVersion7())),
            UserId, false, Now));
        Should.Throw<ArgumentException>(() => session.Post(
            new StockPostingLine(product.Id, StockMovementType.InitialStock, new Quantity(1m), null, StockMovementSource.None),
            UserId, false, Now));
        Should.Throw<ArgumentException>(() => session.Post(
            new StockPostingLine(product.Id, StockMovementType.Damage, new Quantity(-1m), new Money(1m), StockMovementSource.None, "x"),
            UserId, false, Now));
        Should.Throw<ArgumentException>(() => session.Post(
            new StockPostingLine(product.Id, StockMovementType.Sale, new Quantity(-1m), new Money(1m), StockMovementSource.ForSaleItem(Guid.CreateVersion7())),
            UserId, false, Now));
        _inventory.Movements.ShouldBeEmpty();
        product.AverageCost.Amount.ShouldBe(1m);
    }

    [Fact]
    public async Task MissingProductOrStockRow_AreFailures()
    {
        var orphan = CatalogTestData.Product();
        _products.Seed(orphan);
        var session = await LockAsync(orphan.Id, Guid.CreateVersion7());

        var missingProduct = session.Post(Purchase(Guid.CreateVersion7(), 1m, 1m), UserId, false, Now);
        var missingRow = session.Post(Purchase(orphan.Id, 1m, 1m), UserId, false, Now);

        missingProduct.Error!.Code.ShouldBe(CatalogErrors.ProductNotFound);
        missingRow.Error!.Code.ShouldBe(InventoryErrors.StockRecordMissing);
        _inventory.Movements.ShouldBeEmpty();
    }

    [Fact]
    public async Task EachProduct_FractionalPosting_IsRefusedBeforeAnyChange()
    {
        var (product, item) = Seed(onHand: 2m, averageCost: 3m);
        var session = await LockAsync(product.Id);

        var result = session.Post(Purchase(product.Id, 1.5m, 9m), UserId, false, Now);

        result.Error!.Code.ShouldBe(InventoryErrors.QuantityMustBeIntegral);
        item.QuantityOnHand.Value.ShouldBe(2m);
        product.AverageCost.Amount.ShouldBe(3m);
        _inventory.Movements.ShouldBeEmpty();
        session.StageCostChangeAudits("purchase", null).ShouldBe(0);
    }

    [Fact]
    public async Task WeighedProduct_FractionalPurchase_Folds()
    {
        var (product, _) = Seed(onHand: 1m, averageCost: 3m, saleUnit: SaleUnit.Kg);
        var session = await LockAsync(product.Id);

        session.Post(Purchase(product.Id, 0.5m, 6m), UserId, false, Now).IsSuccess.ShouldBeTrue();

        product.AverageCost.Amount.ShouldBe(4m);
    }

    [Fact]
    public async Task FailedReasonRule_SurfacesAsFailure()
    {
        var (product, _) = Seed(onHand: 2m);
        var session = await LockAsync(product.Id);

        var result = session.Post(
            new StockPostingLine(product.Id, StockMovementType.Adjustment, new Quantity(1m), null, StockMovementSource.None, " "),
            UserId, false, Now);

        result.Error!.Code.ShouldBe(InventoryErrors.ReasonRequired);
        _inventory.Movements.ShouldBeEmpty();
    }

    private static StockPostingLine Purchase(Guid productId, decimal quantity, decimal unitCost)
        => new(productId, StockMovementType.Purchase, new Quantity(quantity), new Money(unitCost), StockMovementSource.ForPurchaseItem(Guid.CreateVersion7()));

    private (Product Product, InventoryItem Item) Seed(decimal onHand, decimal averageCost = 0m, SaleUnit saleUnit = SaleUnit.Each)
    {
        var product = CatalogTestData.Product(saleUnit: saleUnit, averageCost: averageCost);
        var item = CatalogTestData.Stock(product.Id, onHand);
        _products.Seed(product);
        _inventory.Seed(item, hasMovements: onHand != 0m);
        return (product, item);
    }

    private Task<StockPostingSession> LockAsync(params Guid[] ids)
        => new StockPostingService(_inventory, _products, _audit).LockAsync(ids, Ct);
}
