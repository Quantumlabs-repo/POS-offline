using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Inventory;
using YourPOS.Application.Security;
using YourPOS.Domain.Inventory;
using YourPOS.Presentation.Catalog;
using static YourPOS.Presentation.Tests.Catalog.CatalogHarness;

namespace YourPOS.Presentation.Tests.Catalog;

public sealed class CorrectAverageCostDialogViewModelTests : IDisposable
{
    private readonly CatalogHarness _h = new();
    private readonly Guid _productId = Guid.NewGuid();
    private readonly Guid _grantId = Guid.NewGuid();

    public CorrectAverageCostDialogViewModelTests()
    {
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Ok(new OverrideGrantIssued(_grantId, OverrideGrantKind.StepUp, DateTimeOffset.UnixEpoch)));
    }

    public void Dispose() => _h.Dispose();

    private CorrectAverageCostDialogViewModel Create()
        => new(_productId, "Olive oil", 1.2375m, 48m, _h.Shell.Localization.FormattingCulture, _h.Dispatcher, _h.Errors, _h.Shell.Session);

    [Fact]
    public async Task Submit_AsksForTheOwnersPassword_ObtainsAStepUpGrant_AndSendsTheGrantWithTheCommand()
    {
        _h.Dispatcher.OnCommand<CorrectAverageCostCommand, AverageCostCorrection>(_ => Ok(new AverageCostCorrection(_productId, 1.2375m, 1.3m, 48m)));
        var vm = Create();
        vm.NewAverageCost = 1.3m;
        vm.Reason = "  opening stock entered at the wrong cost ";

        await vm.SubmitCommand.ExecuteAsync(null);
        vm.StepUpPasswordError!.Key.ShouldBe("StepUp.Password.Required");
        _h.Dispatcher.Commands.OfType<CorrectAverageCostCommand>().ShouldBeEmpty();

        vm.StepUpPassword = new SecretText("owner passphrase");
        await vm.SubmitCommand.ExecuteAsync(null);

        var request = _h.Dispatcher.Commands.OfType<RequestOverrideCommand>().Single();
        request.Permission.ShouldBe(PermissionCodes.InventoryCostCorrect);
        request.RequestName.ShouldBe(nameof(CorrectAverageCostCommand));
        _h.Dispatcher.Commands.OfType<CorrectAverageCostCommand>().Single().ShouldBe(
            new CorrectAverageCostCommand(_productId, 1.3m, "opening stock entered at the wrong cost", _grantId));
        (await vm.Result).ShouldBeTrue();
        vm.StepUpPassword.ShouldBeNull();
    }

    [Theory]
    [InlineData(1.2375, "reason ok", "CorrectCost.Unchanged", null)]
    [InlineData(1.23754, "reason ok", "CorrectCost.Unchanged", null)]
    [InlineData(2.0, "ab", null, "CorrectCost.Reason.Invalid")]
    [InlineData(null, "reason ok", "Error.Validation.Required", null)]
    public async Task Submit_ChecksTheFormFirst_BeforeAnyPasswordIsUsed(double? cost, string reason, string? costError, string? reasonError)
    {
        var vm = Create();
        vm.NewAverageCost = cost is { } value ? (decimal)value : null;
        vm.Reason = reason;
        vm.StepUpPassword = new SecretText("owner passphrase");

        await vm.SubmitCommand.ExecuteAsync(null);

        vm.NewAverageCostError?.Key.ShouldBe(costError);
        vm.ReasonError?.Key.ShouldBe(reasonError);
        _h.Dispatcher.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task ARejectedCorrection_StaysOpen_ShowingTheError()
    {
        _h.Dispatcher.OnCommand<CorrectAverageCostCommand, AverageCostCorrection>(
            _ => Error.Create(ErrorCategory.NotFound, InventoryErrors.StockRecordMissing));
        var vm = Create();
        vm.NewAverageCost = 5m;
        vm.Reason = "valid reason";
        vm.StepUpPassword = new SecretText("owner passphrase");

        await vm.SubmitCommand.ExecuteAsync(null);

        vm.Error.ShouldNotBeNull();
        vm.IsClosed.ShouldBeFalse();
    }

    [Fact]
    public async Task AWrongPassword_ShowsUnderThePasswordField_AndRunsNoCorrection()
    {
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Error.Create(ErrorCategory.Forbidden, IdentityErrorCodes.OverrideInvalidCredentials));
        var vm = Create();
        vm.NewAverageCost = 5m;
        vm.Reason = "valid reason";
        vm.StepUpPassword = new SecretText("not the passphrase");

        await vm.SubmitCommand.ExecuteAsync(null);

        vm.StepUpPasswordError.ShouldNotBeNull();
        _h.Dispatcher.Commands.OfType<CorrectAverageCostCommand>().ShouldBeEmpty();
    }

    [Fact]
    public void TheDialog_ShowsTheCurrentFacts()
    {
        var vm = Create();

        vm.CurrentAverageCost.ShouldBe(1.2375m);
        vm.QuantityOnHandText.ShouldBe("48");
        vm.ProductName.ShouldBe("Olive oil");
    }
}
