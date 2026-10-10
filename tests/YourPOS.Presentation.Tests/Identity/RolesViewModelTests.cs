using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class RolesViewModelTests : IDisposable
{
    private readonly IdentityHarness _h = new();

    public RolesViewModelTests()
    {
        _h.Shell.Session.BeginSession(new UserSession(Guid.NewGuid(), Guid.NewGuid(), "owner", new HashSet<string>([PermissionCodes.RolesManage])) { RoleId = SystemRoles.OwnerId });
        _h.Dispatcher.OnQuery<ListRolesQuery, IReadOnlyList<RoleSummary>>(_ => Result.Success<IReadOnlyList<RoleSummary>>(
        [
            new(SystemRoles.OwnerId, "Owner", true, [.. PermissionCatalog.All.Select(d => d.Code)]),
            new(SystemRoles.ManagerId, "Manager", true, [PermissionCodes.SalesCreate, PermissionCodes.ProductsView]),
            new(SystemRoles.CashierId, "Cashier", true, [PermissionCodes.SalesCreate]),
        ]));
    }

    public void Dispose() => _h.Dispose();

    private RolesViewModel Create() => new(_h.Dispatcher, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, _h.Shell.Session, TestLog.For<RolesViewModel>());

    [Fact]
    public async Task Load_SelectsOwnerFirst_ReadOnly_WithEveryPermissionGranted()
    {
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Roles.Count.ShouldBe(3);
        vm.IsOwnerSelected.ShouldBeTrue();
        vm.IsEditable.ShouldBeFalse();
        vm.Groups.SelectMany(group => group.Items).ShouldAllBe(item => item.IsGranted && !item.IsEditable);
        vm.Groups.Count.ShouldBe(PermissionCatalog.All.Select(d => d.Code.Split('.')[0]).Distinct().Count());
    }

    [Fact]
    public async Task ManagerRole_IsEditable_ExceptOwnerReservedPermissions()
    {
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);

        vm.SelectedRole = vm.Roles.Single(role => role.Id == SystemRoles.ManagerId);

        var items = vm.Groups.SelectMany(group => group.Items).ToList();
        items.Where(item => item.IsGranted).Select(item => item.Code).ShouldBe([PermissionCodes.SalesCreate, PermissionCodes.ProductsView], ignoreOrder: true);
        items.Where(item => item.IsOwnerReserved).ShouldAllBe(item => !item.IsEditable && !item.IsGranted);
        items.Where(item => !item.IsOwnerReserved).ShouldAllBe(item => item.IsEditable);
        vm.IsDirty.ShouldBeFalse();
    }

    [Fact]
    public async Task EditingMarksDirty_RevertingClears_AndSaveSendsTheGrantedSetWithAStepUp()
    {
        var grant = Guid.NewGuid();
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Result.Success(new OverrideGrantIssued(grant, OverrideGrantKind.StepUp, DateTimeOffset.UnixEpoch)));
        _h.Dispatcher.OnCommand<UpdateRolePermissionsCommand, Unit>(_ => Result.Success(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.SelectedRole = vm.Roles.Single(role => role.Id == SystemRoles.CashierId);
        var discount = vm.Groups.SelectMany(group => group.Items).Single(item => item.Code == PermissionCodes.SalesDiscountApply);

        discount.IsGranted = true;
        vm.IsDirty.ShouldBeTrue();
        discount.IsGranted = false;
        vm.IsDirty.ShouldBeFalse();
        discount.IsGranted = true;
        vm.RevertCommand.Execute(null);
        vm.Groups.SelectMany(group => group.Items).Single(item => item.Code == PermissionCodes.SalesDiscountApply).IsGranted.ShouldBeFalse();

        vm.Groups.SelectMany(group => group.Items).Single(item => item.Code == PermissionCodes.SalesDiscountApply).IsGranted = true;
        var save = vm.SaveCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmWithPasswordDialogViewModel>();
        dialog.StepUpPassword = Secret("owner passphrase");
        await dialog.ConfirmCommand.ExecuteAsync(null);
        await save;

        var command = _h.Dispatcher.Commands.OfType<UpdateRolePermissionsCommand>().Single();
        command.RoleId.ShouldBe(SystemRoles.CashierId);
        command.Permissions.ShouldBe([PermissionCodes.SalesCreate, PermissionCodes.SalesDiscountApply]);
        command.GrantId.ShouldBe(grant);
        _h.Dispatcher.Commands.OfType<RequestOverrideCommand>().Single().RequestName.ShouldBe(nameof(UpdateRolePermissionsCommand));
    }
}
