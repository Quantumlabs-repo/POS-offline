using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Catalog;

public sealed class CategoriesViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();

    public void Dispose() => _h.Dispose();

    private CategoriesViewModel Create() => new(
        _h.Dispatcher, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, _h.Shell.Session, TestLog.For<CategoriesViewModel>());

    [Fact]
    public async Task Load_ListsEveryCategory_WithStatus()
    {
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Rows.Select(row => (row.Name, row.ProductCountText, row.IsActive)).ShouldBe([("Drinks", "2", true), ("Snacks", "0", false)]);
    }

    [Fact]
    public async Task Add_PromptsForTheName_ValidatesDuplicatesLocally_AndCreates()
    {
        _h.Dispatcher.OnCommand<CreateCategoryCommand, Guid>(_ => Ok(Guid.NewGuid()));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        var action = vm.AddCommand.ExecuteAsync(null);
        var prompt = _h.Shell.DialogHost.Current.ShouldBeOfType<PromptDialogViewModel>();
        prompt.Text = "  drinks ";
        prompt.SubmitCommand.Execute(null);
        prompt.Error!.Key.ShouldBe("Error.Catalog.DuplicateCategoryName");
        prompt.Text = "   ";
        prompt.SubmitCommand.Execute(null);
        prompt.Error!.Key.ShouldBe("Categories.Name.Invalid");
        prompt.Text = " Frozen ";
        prompt.SubmitCommand.Execute(null);
        await action;

        _h.Dispatcher.Commands.OfType<CreateCategoryCommand>().Single().ShouldBe(new CreateCategoryCommand("Frozen"));
    }

    [Fact]
    public async Task Rename_StartsFromTheCurrentName_AndAcceptsItsOwnNameCaseChange()
    {
        _h.Dispatcher.OnCommand<UpdateCategoryCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[0];

        var action = vm.RenameCommand.ExecuteAsync(null);
        var prompt = _h.Shell.DialogHost.Current.ShouldBeOfType<PromptDialogViewModel>();
        prompt.Text.ShouldBe("Drinks");
        prompt.Text = "DRINKS";
        prompt.SubmitCommand.Execute(null);
        await action;

        _h.Dispatcher.Commands.OfType<UpdateCategoryCommand>().Single().Name.ShouldBe("DRINKS");
    }

    [Fact]
    public async Task Toggle_SendsTheOppositeState_AndAUserWithoutManageCannot()
    {
        _h.Dispatcher.OnCommand<SetCategoryActiveCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows[1];

        await vm.ToggleActiveCommand.ExecuteAsync(null);
        _h.Dispatcher.Commands.OfType<SetCategoryActiveCommand>().Single().IsActive.ShouldBeTrue();

        _h.SignIn(PermissionCodes.ProductsView);
        var viewer = Create();
        await viewer.OnNavigatedToAsync(null, Ct);
        viewer.Selected = viewer.Rows[0];
        viewer.AddCommand.CanExecute(null).ShouldBeFalse();
        viewer.RenameCommand.CanExecute(null).ShouldBeFalse();
        viewer.ToggleActiveCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Search_FiltersLocally_AndNoCategoriesIsEmpty()
    {
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.SearchText = "sna";
        vm.Rows.Select(row => row.Name).ShouldBe(["Snacks"]);
        vm.SearchText = "zzz";
        vm.HasNoMatches.ShouldBeTrue();

        _h.Categories.Clear();
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.SearchText = string.Empty;
        vm.IsEmpty.ShouldBeTrue();
    }
}
