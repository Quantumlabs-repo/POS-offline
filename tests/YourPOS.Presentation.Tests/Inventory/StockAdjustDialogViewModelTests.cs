using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Tests.Catalog;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Inventory;

public sealed class StockAdjustDialogViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();
    private readonly Guid _productId = Guid.NewGuid();

    public void Dispose() => _h.Dispose();

    private StockAdjustDialogViewModel Create(bool hasMovements = true, decimal onHand = 10m, decimal? cost = 2m, StockAdjustmentKind? preset = null, SaleUnit unit = SaleUnit.Each)
        => new(
            new StockAdjustTarget(_productId, "Water", unit, onHand, cost, hasMovements), preset, _h.Dispatcher, _h.Errors,
            _h.Shell.Localization.FormattingCulture);

    [Fact]
    public void OpeningStock_IsOffered_OnlyForAProductWithoutMovements_AndIsTheDefaultThen()
    {
        var fresh = Create(hasMovements: false, onHand: 0m);
        var used = Create();

        fresh.Kinds.Select(option => option.Kind).ShouldContain(StockAdjustmentKind.InitialStock);
        fresh.SelectedKind.Kind.ShouldBe(StockAdjustmentKind.InitialStock);
        used.Kinds.Select(option => option.Kind).ShouldBe(
            [StockAdjustmentKind.Increase, StockAdjustmentKind.Decrease, StockAdjustmentKind.Damage, StockAdjustmentKind.CountedQuantity]);
        used.SelectedKind.Kind.ShouldBe(StockAdjustmentKind.Increase);
    }

    [Theory]
    [InlineData(StockAdjustmentKind.Increase, 4, 14, false)]
    [InlineData(StockAdjustmentKind.Decrease, 4, 6, false)]
    [InlineData(StockAdjustmentKind.Damage, 12, -2, true)]
    [InlineData(StockAdjustmentKind.CountedQuantity, 7, 7, false)]
    public void ThePreview_ShowsTheStockAfterTheChange_AndFlagsAnythingBelowZero(StockAdjustmentKind kind, int quantity, int expected, bool negative)
    {
        var vm = Create();
        vm.SelectedKind = vm.Kinds.Single(option => option.Kind == kind);

        vm.Quantity = quantity;

        vm.NewQuantity.ShouldBe(expected);
        vm.NewQuantityIsNegative.ShouldBe(negative);
        vm.NewQuantityText.ShouldBe(expected < 0 ? "−" + (-expected) : expected.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task ARemoval_NeedsAReason_AndSendsTheKindWithIt()
    {
        _h.Dispatcher.OnCommand<AdjustStockCommand, StockAdjustmentResult>(_ => Ok(new StockAdjustmentResult(Guid.NewGuid(), 10m, -2m, 8m)));
        var vm = Create();
        vm.SelectedKind = vm.Kinds.Single(option => option.Kind == StockAdjustmentKind.Damage);
        vm.Quantity = 2m;

        await vm.SubmitCommand.ExecuteAsync(null);
        vm.ReasonError.ShouldNotBeNull();
        _h.Dispatcher.Commands.ShouldBeEmpty();

        vm.Reason = "  dropped  ";
        await vm.SubmitCommand.ExecuteAsync(null);

        _h.Dispatcher.Commands.OfType<AdjustStockCommand>().Single().ShouldBe(
            new AdjustStockCommand(_productId, StockAdjustmentKind.Damage, 2m, null, "dropped"));
        (await vm.Result).ShouldBeTrue();
    }

    [Fact]
    public async Task OpeningStock_RequiresTheUnitCost_SendsNoReason_AndShowsNoAverageNote()
    {
        _h.Dispatcher.OnCommand<AdjustStockCommand, StockAdjustmentResult>(_ => Ok(new StockAdjustmentResult(Guid.NewGuid(), 0m, 5m, 5m)));
        var vm = Create(hasMovements: false, onHand: 0m, cost: 0m);
        vm.RequiresUnitCost.ShouldBeTrue();
        vm.RequiresReason.ShouldBeFalse();
        vm.Quantity = 5m;

        await vm.SubmitCommand.ExecuteAsync(null);
        vm.UnitCostError.ShouldNotBeNull();
        _h.Dispatcher.Commands.ShouldBeEmpty();

        vm.UnitCost = 2.125m;
        await vm.SubmitCommand.ExecuteAsync(null);

        _h.Dispatcher.Commands.OfType<AdjustStockCommand>().Single().ShouldBe(
            new AdjustStockCommand(_productId, StockAdjustmentKind.InitialStock, 5m, 2.125m, null));
    }

    [Fact]
    public void AddedStock_MentionsTheCurrentAverage_OnlyWhenCostIsVisible()
    {
        Create(cost: 2m).ShowsAverageCost.ShouldBeTrue();
        Create(cost: null).ShowsAverageCost.ShouldBeFalse();
    }

    [Fact]
    public async Task AServerRejection_StaysInTheDialog_UnderTheQuantity()
    {
        _h.Dispatcher.OnCommand<AdjustStockCommand, StockAdjustmentResult>(
            _ => Error.Create(ErrorCategory.BusinessRule, YourPOS.Domain.Inventory.InventoryErrors.NegativeStockNotAllowed));
        var vm = Create();
        vm.SelectedKind = vm.Kinds.Single(option => option.Kind == StockAdjustmentKind.Decrease);
        vm.Quantity = 50m;
        vm.Reason = "recount";

        await vm.SubmitCommand.ExecuteAsync(null);

        vm.Error.ShouldNotBeNull();
        vm.IsClosed.ShouldBeFalse();
        vm.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void WeightedProducts_ShowThreeDecimals()
    {
        Create(unit: SaleUnit.Kg).QuantityDecimals.ShouldBe(3);
        Create().QuantityDecimals.ShouldBe(0);
    }
}
