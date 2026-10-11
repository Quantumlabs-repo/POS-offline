using Microsoft.Extensions.Time.Testing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Inventory;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Tests.Catalog;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Inventory;

public sealed class InventoryViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();
    private readonly List<StockLevelDto> _levels = [];
    private readonly List<StockMovementDto> _movements = [];

    public InventoryViewModelTests()
    {
        _h.Dispatcher.OnQuery<GetStockLevelsQuery, PagedResult<StockLevelDto>>(
            query =>
            {
                var matches = _levels
                    .Where(level => !query.LowStockOnly || level.IsLowStock)
                    .Where(level => query.Term is null || level.Name.Contains(query.Term, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                return Ok(new PagedResult<StockLevelDto>([.. matches.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)], matches.Count, query.Page, query.PageSize));
            });
        _h.Dispatcher.OnQuery<GetStockMovementsQuery, PagedResult<StockMovementDto>>(
            query => Ok(new PagedResult<StockMovementDto>([.. _movements], _movements.Count, query.Page, query.PageSize)));
        _h.Dispatcher.OnQuery<GetLowStockQuery, IReadOnlyList<StockLevelDto>>(_ => Ok<IReadOnlyList<StockLevelDto>>([.. _levels.Where(level => level.IsLowStock)]));
    }

    public void Dispose() => _h.Dispose();

    private InventoryViewModel Create() => new(
        _h.Dispatcher, _h.Errors, _h.Shell.Status, _h.Shell.Session, _h.Shell.Localization, _h.Stock,
        new FakeTimeProvider(), TestLog.For<InventoryViewModel>());

    [Fact]
    public async Task Levels_ShowQuantityStatusAndCost_ForACostVisibleUser()
    {
        _levels.AddRange([Level("Water", 12m), Level("Rice", 2.5m, low: true), Level("Gum", -1m)]);
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Levels.Select(row => (row.Name, row.QuantityText, row.StatusTone)).ShouldBe(
        [
            ("Water", "12", BadgeTone.Success),
            ("Rice", "2.500", BadgeTone.Warning),
            ("Gum", "−1", BadgeTone.Danger),
        ]);
        vm.Levels[0].StockValue.ShouldBe(24m);
        vm.ShowsCost.ShouldBeTrue();
        vm.IsLevelsTab.ShouldBeTrue();
    }

    [Fact]
    public async Task ACashierWithInventoryView_SeesNoCost_AndCannotAdjust()
    {
        _h.SignIn(PermissionCodes.InventoryView);
        _levels.Add(Level(cost: null));
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);
        vm.SelectedLevel = vm.Levels[0];

        vm.ShowsCost.ShouldBeFalse();
        vm.Levels[0].AverageCost.ShouldBeNull();
        vm.AdjustStockCommand.CanExecute(null).ShouldBeFalse();
        vm.ShowHistoryCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task LowStockOnly_UsesTheRankedLowStockQuery_AndFiltersTheTermLocally()
    {
        _levels.AddRange([Level("Water", 1m, low: true), Level("Rice", 2m, low: true), Level("Tea", 50m)]);
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.LowStockOnly = true;
        await vm.PendingLoad;
        vm.Levels.Select(row => row.Name).ShouldBe(["Water", "Rice"]);

        vm.SearchText = "ric";
        await vm.PendingLoad;
        vm.Levels.Select(row => row.Name).ShouldBe(["Rice"]);
        _h.Dispatcher.Queries.OfType<GetStockLevelsQuery>().Last().LowStockOnly.ShouldBeTrue();
        _h.Dispatcher.Queries.OfType<GetLowStockQuery>().ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowHistory_SwitchesToTheMovements_FilteredToTheProduct()
    {
        _levels.Add(Level("Water"));
        _movements.Add(Movement(StockMovementType.Damage, -2m, seq: 2));
        _movements.Add(Movement(StockMovementType.InitialStock, 17m, seq: 1));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.SelectedLevel = vm.Levels[0];

        await vm.ShowHistoryCommand.ExecuteAsync(null);

        vm.IsMovementsTab.ShouldBeTrue();
        vm.HasProductFilter.ShouldBeTrue();
        var query = _h.Dispatcher.Queries.OfType<GetStockMovementsQuery>().Last();
        query.ProductId.ShouldBe(_levels[0].ProductId);
        vm.Movements.Select(row => (row.ChangeText, row.TypeTone)).ShouldBe([("−2", BadgeTone.Danger), ("+17", BadgeTone.Neutral)]);
        System.Text.RegularExpressions.Regex.IsMatch(vm.Movements[0].OccurredAtText, @"2026.*0?9[:.]30").ShouldBeTrue(vm.Movements[0].OccurredAtText);

        await vm.ClearProductFilterCommand.ExecuteAsync(null);
        vm.HasProductFilter.ShouldBeFalse();
        _h.Dispatcher.Queries.OfType<GetStockMovementsQuery>().Last().ProductId.ShouldBeNull();
    }

    [Fact]
    public async Task TheTypeFilter_AndTheTabRadioButtons_LoadTheMovements()
    {
        _movements.Add(Movement());
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.IsMovementsTab = true;
        await vm.PendingLoad;
        vm.Tab.ShouldBe(InventoryTab.Movements);
        vm.IsLevelsTab.ShouldBeFalse();

        vm.SelectedType = vm.TypeFilters.Single(option => option.Type == StockMovementType.Sale);
        await vm.PendingLoad;

        _h.Dispatcher.Queries.OfType<GetStockMovementsQuery>().Last().Types.ShouldBe([StockMovementType.Sale]);
    }

    [Fact]
    public async Task AdjustStock_PostsThroughTheDialog_AndRefreshesTheLevels()
    {
        _levels.Add(Level("Water", 10m));
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(_levels[0].ProductId)));
        _h.Dispatcher.OnCommand<AdjustStockCommand, StockAdjustmentResult>(_ => Ok(new StockAdjustmentResult(Guid.NewGuid(), 10m, 3m, 13m)));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.SelectedLevel = vm.Levels[0];

        var action = vm.AdjustStockCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<StockAdjustDialogViewModel>();
        dialog.Quantity = 3m;
        dialog.Reason = "supplier bonus";
        await dialog.SubmitCommand.ExecuteAsync(null);
        await action;

        _h.Dispatcher.Queries.OfType<GetStockLevelsQuery>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task EmptyAndFilteredStates_AreDistinct_AndALoadErrorIsShown()
    {
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.IsLevelsEmpty.ShouldBeTrue();

        vm.SearchText = "zzz";
        await vm.PendingLoad;
        vm.LevelsHaveNoMatches.ShouldBeTrue();
        vm.IsLevelsEmpty.ShouldBeFalse();

        _h.Dispatcher.OnQuery<GetStockLevelsQuery, PagedResult<StockLevelDto>>(
            _ => Error.Create(ErrorCategory.BusinessRule, "Database.Unavailable"));
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.HasLoadError.ShouldBeTrue();
    }
}
