using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Inventory;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Catalog;

public sealed class ProductsViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();

    public void Dispose() => _h.Dispose();

    private ProductsViewModel Create() => new(
        _h.Dispatcher, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, _h.Shell.Session, _h.Shell.Localization, _h.Stock,
        TestLog.For<ProductsViewModel>());

    private ListProductsQuery LastList() => _h.Dispatcher.Queries.OfType<ListProductsQuery>().Last();

    [Fact]
    public async Task Load_ShowsRows_WithStatusBadges_AndStockFormattedBySaleUnit()
    {
        _h.Products.AddRange(
        [
            Summary("Water", onHand: 12m),
            Summary("Rice", onHand: 2.5m, low: true, unit: SaleUnit.Kg),
            Summary("Gum", onHand: -3m),
            Summary("Old", active: false),
        ]);
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Rows.Select(row => (row.Name, row.StockText, row.StatusTone)).ShouldBe(
        [
            ("Water", "12", BadgeTone.Success),
            ("Rice", "2.500", BadgeTone.Warning),
            ("Gum", "−3", BadgeTone.Danger),
            ("Old", "10", BadgeTone.Neutral),
        ]);
        vm.CategoryFilters.Count.ShouldBe(3);
        vm.HasLoaded.ShouldBeTrue();
        vm.IsLoading.ShouldBeFalse();
        vm.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public async Task ChangingAFilter_QueriesTheServer_FromPageOne_WithTheFilterValues()
    {
        _h.Products.Add(Summary());
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.SearchText = "  ماء ";
        await vm.PendingLoad;
        LastList().Term.ShouldBe("ماء");
        vm.SelectedCategory = vm.CategoryFilters[1];
        await vm.PendingLoad;
        LastList().CategoryId.ShouldBe(_h.Categories[0].CategoryId);
        vm.SelectedStatus = vm.StatusFilters[2];
        vm.LowStockOnly = true;
        vm.SortDescending = true;
        vm.SelectedSort = vm.SortOptions[2];
        await vm.PendingLoad;

        var query = LastList();
        (query.Status, query.LowStockOnly, query.Direction, query.SortBy, query.Page)
            .ShouldBe((ProductStatusFilter.All, true, Application.Common.SortDirection.Descending, ProductSortField.SalePrice, 1));
    }

    [Fact]
    public async Task NoProducts_IsEmpty_ButNoMatchesWithAFilter_OffersToClearIt()
    {
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.IsEmpty.ShouldBeTrue();
        vm.HasNoMatches.ShouldBeFalse();

        vm.SearchText = "zzz";
        await vm.PendingLoad;
        vm.IsEmpty.ShouldBeFalse();
        vm.HasNoMatches.ShouldBeTrue();

        vm.ClearFiltersCommand.Execute(null);
        await vm.PendingLoad;
        vm.SearchText.ShouldBeEmpty();
        vm.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public async Task Paging_ReportsTheRange_AndMovesBetweenPages()
    {
        for (var i = 0; i < 120; i++)
        {
            _h.Products.Add(Summary($"P{i:000}"));
        }

        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.Pager.IsPaged.ShouldBeTrue();
        vm.Pager.Summary.Args!["from"].ShouldBe(1);
        vm.Pager.Summary.Args["to"].ShouldBe(50);
        vm.Pager.Summary.Args["total"].ShouldBe(120);
        vm.PreviousPageCommand.CanExecute(null).ShouldBeFalse();

        await vm.NextPageCommand.ExecuteAsync(null);
        await vm.NextPageCommand.ExecuteAsync(null);

        vm.Rows.Count.ShouldBe(20);
        vm.Rows[0].Name.ShouldBe("P100");
        vm.Pager.CanNext.ShouldBeFalse();
        vm.Pager.Summary.Args["from"].ShouldBe(101);
    }

    [Fact]
    public async Task ALoadFailure_ShowsAnErrorState_ThatRetryClears()
    {
        _h.Dispatcher.OnQuery<ListProductsQuery, PagedResult<ProductSummaryDto>>(_ => IdentityHarnessError());
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.HasLoadError.ShouldBeTrue();
        vm.Rows.ShouldBeEmpty();

        _h.Dispatcher.OnQuery<ListProductsQuery, PagedResult<ProductSummaryDto>>(query => Ok(Page([Summary()], query.Page, query.PageSize)));
        await vm.RefreshCommand.ExecuteAsync(null);

        vm.HasLoadError.ShouldBeFalse();
        vm.Rows.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Deactivate_AsksFirst_ThenSendsTheCommand_AndReloads()
    {
        var product = Summary();
        _h.Products.Add(product);
        _h.Dispatcher.OnCommand<SetProductActiveCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        var action = vm.ToggleActiveCommand.ExecuteAsync(null);
        var confirm = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmDialogViewModel>();
        confirm.IsDestructive.ShouldBeTrue();
        confirm.ConfirmCommand.Execute(null);
        await action;

        _h.Dispatcher.Commands.OfType<SetProductActiveCommand>().Single().ShouldBe(new SetProductActiveCommand(product.ProductId, false));
        _h.Dispatcher.Queries.OfType<ListProductsQuery>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Activate_NeedsNoConfirmation()
    {
        var product = Summary(active: false);
        _h.Products.Add(product);
        _h.Dispatcher.OnCommand<SetProductActiveCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        await vm.ToggleActiveCommand.ExecuteAsync(null);

        _h.Shell.DialogHost.IsDialogOpen.ShouldBeFalse();
        _h.Dispatcher.Commands.OfType<SetProductActiveCommand>().Single().IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task AUserWithoutManage_CannotAddOrToggle_ButCanStillEdit()
    {
        _h.SignIn(PermissionCodes.ProductsView);
        _h.Products.Add(Summary());
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        vm.AddCommand.CanExecute(null).ShouldBeFalse();
        vm.ToggleActiveCommand.CanExecute(null).ShouldBeFalse();
        vm.AdjustStockCommand.CanExecute(null).ShouldBeFalse();
        vm.EditCommand.CanExecute(null).ShouldBeTrue();
        vm.ShowsCost.ShouldBeFalse();
    }

    [Fact]
    public async Task Edit_OpensTheEditorWithTheDetails_AndTheBreadcrumbShowsTheName()
    {
        var product = Summary();
        _h.Products.Add(product);
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(product.ProductId)));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        await vm.EditCommand.ExecuteAsync(null);

        vm.IsEditing.ShouldBeTrue();
        vm.ShowList.ShouldBeFalse();
        vm.Editor!.Name.ShouldBe("Water 1L");
        vm.BreadcrumbDetail.ShouldBe("Water 1L");
    }

    [Fact]
    public async Task LeavingWithUnsavedEdits_AsksToDiscard_AndStaysWhenKept()
    {
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details()));
        _h.Products.Add(Summary());
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];
        await vm.EditCommand.ExecuteAsync(null);
        (await vm.OnNavigatingFromAsync(Ct)).ShouldBeTrue();

        vm.Editor!.Name = "Changed";
        var leaving = vm.OnNavigatingFromAsync(Ct);
        var confirm = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmDialogViewModel>();
        confirm.DeclineCommand.Execute(null);

        (await leaving).ShouldBeFalse();
    }

    [Fact]
    public async Task AdjustStock_OpensTheDialogForTheSelectedProduct_AndReloadsWhenPosted()
    {
        var product = Summary();
        _h.Products.Add(product);
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(product.ProductId)));
        _h.Dispatcher.OnCommand<AdjustStockCommand, StockAdjustmentResult>(_ => Ok(new StockAdjustmentResult(Guid.NewGuid(), 10m, 5m, 15m)));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        var action = vm.AdjustStockCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<StockAdjustDialogViewModel>();
        dialog.Quantity = 5m;
        dialog.Reason = "found";
        await dialog.SubmitCommand.ExecuteAsync(null);
        await action;

        _h.Dispatcher.Commands.OfType<AdjustStockCommand>().Single().ShouldBe(
            new AdjustStockCommand(product.ProductId, StockAdjustmentKind.Increase, 5m, null, "found"));
        _h.Dispatcher.Queries.OfType<ListProductsQuery>().Count().ShouldBe(2);
    }

    private static Result<PagedResult<ProductSummaryDto>> IdentityHarnessError()
        => YourPOS.Application.Common.Error.Create(ErrorCategory.BusinessRule, "Database.Unavailable");
}
