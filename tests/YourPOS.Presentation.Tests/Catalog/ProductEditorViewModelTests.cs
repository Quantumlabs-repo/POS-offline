using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Inventory;
using YourPOS.Application.Security;
using YourPOS.Domain.Catalog;
using YourPOS.Presentation.Catalog;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Inventory;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Catalog;

public sealed class ProductEditorViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();
    private readonly List<Guid> _saved = [];
    private int _closed;

    public void Dispose() => _h.Dispose();

    private ProductEditorViewModel Create(ProductDetailsDto? existing = null)
        => new(
            existing, _h.Categories, _h.Dispatcher, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, _h.Shell.Session, _h.Stock,
            _h.Shell.Localization.FormattingCulture,
            id =>
            {
                _saved.Add(id);
                return Task.CompletedTask;
            },
            () =>
            {
                _closed++;
                return Task.CompletedTask;
            });

    [Fact]
    public async Task Create_SendsTheCommand_WithBarcodesAddedLocally_AndReportsTheNewId()
    {
        var newId = Guid.NewGuid();
        _h.Dispatcher.OnCommand<CreateProductCommand, Guid>(_ => Ok(newId));
        var vm = Create();
        vm.Name = "  Olive oil 1L ";
        vm.Sku = "OIL-1";
        vm.SelectedCategory = vm.Categories[1];
        vm.SalePrice = 9.5m;
        vm.NewBarcode = " 6001 ";
        await vm.AddBarcodeCommand.ExecuteAsync(null);
        vm.NewBarcode = "6002";
        await vm.AddBarcodeCommand.ExecuteAsync(null);

        await vm.SaveCommand.ExecuteAsync(null);

        var command = _h.Dispatcher.Commands.OfType<CreateProductCommand>().Single();
        command.Name.ShouldBe("Olive oil 1L");
        command.Sku.ShouldBe("OIL-1");
        command.CategoryId.ShouldBe(_h.Categories[0].CategoryId);
        command.SalePrice.ShouldBe(9.5m);
        command.TaxRatePercent.ShouldBeNull();
        command.Barcodes.ShouldBe(["6001", "6002"]);
        _saved.ShouldBe([newId]);
        _h.Dispatcher.Commands.OfType<AddBarcodeCommand>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Save_ChecksTheRequiredFieldsFirst_AndSendsNothing()
    {
        var vm = Create();

        await vm.SaveCommand.ExecuteAsync(null);

        vm.NameError.ShouldNotBeNull();
        vm.PriceError.ShouldNotBeNull();
        _h.Dispatcher.Commands.ShouldBeEmpty();
        _saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task ServerFieldErrors_LandOnTheirFields_AndDuplicateSkuIsShownUnderTheSku()
    {
        _h.Dispatcher.OnCommand<CreateProductCommand, Guid>(_ => Error.Create(ErrorCategory.Conflict, CatalogErrors.DuplicateSku));
        var vm = Create();
        vm.Name = "Tea";
        vm.SalePrice = 1m;

        await vm.SaveCommand.ExecuteAsync(null);

        vm.SkuError!.Key.ShouldBe("Error." + CatalogErrors.DuplicateSku);
        vm.Error.ShouldBeNull();
        _saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_SendsUpdate_AndTheSeparatePriceCommand_OnlyWhenThePriceChanged()
    {
        var id = Guid.NewGuid();
        _h.Dispatcher.OnCommand<UpdateProductCommand, Unit>(_ => Ok(Unit.Value));
        _h.Dispatcher.OnCommand<ChangeProductPriceCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create(Details(id));

        vm.Name = "Water 1.5L";
        await vm.SaveCommand.ExecuteAsync(null);
        _h.Dispatcher.Commands.OfType<ChangeProductPriceCommand>().ShouldBeEmpty();
        var update = _h.Dispatcher.Commands.OfType<UpdateProductCommand>().Single();
        update.ProductId.ShouldBe(id);
        update.Name.ShouldBe("Water 1.5L");
        update.TaxRatePercent.ShouldBe(11m);

        vm.SalePrice = 2m;
        await vm.SaveCommand.ExecuteAsync(null);

        _h.Dispatcher.Commands.OfType<ChangeProductPriceCommand>().Single().ShouldBe(new ChangeProductPriceCommand(id, 2m));
        _saved.ShouldBe([id, id]);
    }

    [Fact]
    public async Task APriceFailure_KeepsTheFormOpen_WithTheErrorOnThePrice_AndFreshDetails()
    {
        var id = Guid.NewGuid();
        _h.Dispatcher.OnCommand<UpdateProductCommand, Unit>(_ => Ok(Unit.Value));
        _h.Dispatcher.OnCommand<ChangeProductPriceCommand, Unit>(_ => Error.Create(ErrorCategory.Validation, CatalogErrors.InvalidPrice));
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(id)));
        var vm = Create(Details(id));
        vm.SalePrice = -1m;

        await vm.SaveCommand.ExecuteAsync(null);

        vm.PriceError.ShouldNotBeNull();
        _saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Barcodes_OfAnExistingProduct_AreSavedImmediately_AndAreNotUnsavedWork()
    {
        var id = Guid.NewGuid();
        _h.Dispatcher.OnCommand<AddBarcodeCommand, Unit>(_ => Ok(Unit.Value));
        _h.Dispatcher.OnCommand<RemoveBarcodeCommand, Unit>(_ => Ok(Unit.Value));
        var vm = Create(Details(id, barcodes: ["111"]));

        vm.NewBarcode = "222";
        await vm.AddBarcodeCommand.ExecuteAsync(null);
        await vm.RemoveBarcodeCommand.ExecuteAsync("111");

        vm.Barcodes.ShouldBe(["222"]);
        _h.Dispatcher.Commands.OfType<AddBarcodeCommand>().Single().ShouldBe(new AddBarcodeCommand(id, "222"));
        _h.Dispatcher.Commands.OfType<RemoveBarcodeCommand>().Single().ShouldBe(new RemoveBarcodeCommand(id, "111"));
        vm.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task ADuplicateBarcode_IsShownOnTheBarcodeField_AndNotAdded()
    {
        _h.Dispatcher.OnCommand<AddBarcodeCommand, Unit>(_ => Error.Create(ErrorCategory.Conflict, CatalogErrors.DuplicateBarcode));
        var vm = Create(Details());

        vm.NewBarcode = "999";
        await vm.AddBarcodeCommand.ExecuteAsync(null);

        vm.BarcodeError!.Key.ShouldBe("Error." + CatalogErrors.DuplicateBarcode);
        vm.Barcodes.ShouldBe(["5000111"]);
    }

    [Fact]
    public async Task Cancel_WithEdits_AsksBeforeDiscarding()
    {
        var vm = Create(Details());
        vm.Name = "Changed";

        var cancel = vm.CancelCommand.ExecuteAsync(null);
        var confirm = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmDialogViewModel>();
        confirm.DeclineCommand.Execute(null);
        await cancel;
        _closed.ShouldBe(0);

        var again = vm.CancelCommand.ExecuteAsync(null);
        _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmDialogViewModel>().ConfirmCommand.Execute(null);
        await again;
        _closed.ShouldBe(1);
    }

    [Fact]
    public async Task Cancel_WithoutEdits_ClosesAtOnce()
    {
        var vm = Create(Details());

        await vm.CancelCommand.ExecuteAsync(null);

        _closed.ShouldBe(1);
        _h.Shell.DialogHost.IsDialogOpen.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    public void CostFacts_FollowThePermissions(bool owner, bool showsCost, bool hasCostColumn, bool canCorrect)
    {
        _h.SignIn(owner ? OwnerPermissions : [PermissionCodes.ProductsView, PermissionCodes.ProductsManage]);

        var vm = Create(Details(averageCost: 1.2375m));

        vm.ShowsCost.ShouldBe(showsCost);
        vm.AverageCost.ShouldBe(1.2375m);
        vm.ShowsCorrectCost.ShouldBe(hasCostColumn);
        vm.CanCorrectCost.ShouldBe(canCorrect);
    }

    [Fact]
    public void ACashier_SeesNoCost_AndCannotSave()
    {
        _h.SignIn(PermissionCodes.ProductsView);

        var vm = Create(Details(averageCost: null));

        vm.ShowsCost.ShouldBeFalse();
        vm.AverageCost.ShouldBeNull();
        vm.ShowsCorrectCost.ShouldBeFalse();
        vm.CanManage.ShouldBeFalse();
        vm.SaveCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void OpeningStock_IsOfferedOnlyWhileTheProductHasNoMovements()
    {
        Create(Details(hasMovements: false)).CanEnterOpeningStock.ShouldBeTrue();
        Create(Details(hasMovements: true)).CanEnterOpeningStock.ShouldBeFalse();
        Create().CanEnterOpeningStock.ShouldBeFalse();
    }

    [Fact]
    public async Task CorrectAverageCost_RunsTheOwnersStepUpForm_ThenRefreshesTheDetails()
    {
        var id = Guid.NewGuid();
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Ok(new OverrideGrantIssued(Guid.NewGuid(), OverrideGrantKind.StepUp, DateTimeOffset.UnixEpoch)));
        _h.Dispatcher.OnCommand<CorrectAverageCostCommand, AverageCostCorrection>(_ => Ok(new AverageCostCorrection(id, 1m, 1.3m, 10m)));
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(id, averageCost: 1.3m)));
        var vm = Create(Details(id, averageCost: 1m));

        var action = vm.CorrectAverageCostCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<CorrectAverageCostDialogViewModel>();
        dialog.NewAverageCost = 1.3m;
        dialog.Reason = "wrong opening cost";
        dialog.StepUpPassword = new SecretText("owner passphrase");
        await dialog.SubmitCommand.ExecuteAsync(null);
        await action;

        vm.AverageCost.ShouldBe(1.3m);
    }

    [Fact]
    public async Task OpeningStock_GoesThroughTheLauncher_WithTheInitialStockPreset()
    {
        var id = Guid.NewGuid();
        _h.Dispatcher.OnQuery<GetProductDetailsQuery, ProductDetailsDto>(_ => Ok(Details(id, onHand: 0m, hasMovements: false)));
        var vm = Create(Details(id, onHand: 0m, hasMovements: false));

        var action = vm.EnterOpeningStockCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<StockAdjustDialogViewModel>();

        dialog.SelectedKind.Kind.ShouldBe(StockAdjustmentKind.InitialStock);
        dialog.Cancel();
        await action;
    }
}
