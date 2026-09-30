using System.Reflection;
using YourPOS.Application.Authorization;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class PermissionCatalogTests
{
    [Fact]
    public void Codes_AreUnique_AndMatchPermissionCodesConstants()
    {
        var codes = PermissionCatalog.All.Select(p => p.Code).ToList();
        var constants = typeof(PermissionCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (string)f.GetRawConstantValue()!).ToList();

        codes.Count.ShouldBe(42);
        codes.Distinct(StringComparer.Ordinal).Count().ShouldBe(codes.Count);
        codes.ShouldBe(constants, ignoreOrder: true);
        codes.ShouldAllBe(c => c == c.ToLowerInvariant() && c.Contains('.', StringComparison.Ordinal));
    }

    [Fact]
    public void Owner_HoldsEveryPermission()
        => PermissionCatalog.DefaultPermissionsFor(SystemRole.Owner).Count.ShouldBe(PermissionCatalog.All.Count);

    [Fact]
    public void OwnerReservedPermissions_AreGrantedOnlyToOwner_AndNeverOverrideEligible()
    {
        var reserved = PermissionCatalog.All.Where(p => p.IsOwnerReserved).ToList();

        reserved.Select(p => p.Code).ShouldBe(
            [PermissionCodes.InventoryCostCorrect, PermissionCodes.InventoryReconcile, PermissionCodes.RolesManage,
             PermissionCodes.SettingsManage, PermissionCodes.BackupRestore, PermissionCodes.LicenseManage],
            ignoreOrder: true);
        reserved.ShouldAllBe(p => p.DefaultRoles.Count == 1 && p.DefaultRoles.Contains(SystemRole.Owner) && !p.IsOverrideEligible);
    }

    [Fact]
    public void OverrideEligible_MatchesMatrix_AndIsNeverAlsoGrantedToCashier()
    {
        PermissionCatalog.All.Where(p => p.IsOverrideEligible).Select(p => p.Code).ShouldBe(
            [PermissionCodes.SalesDiscountOverride, PermissionCodes.SalesReceiptReprint, PermissionCodes.SalesDraftVoid,
             PermissionCodes.ReturnsCreate, PermissionCodes.CashMovementCreate, PermissionCodes.CashDrawerOpen],
            ignoreOrder: true);
        PermissionCatalog.All.Where(p => p.IsOverrideEligible).ShouldAllBe(p => !p.DefaultRoles.Contains(SystemRole.Cashier));
    }

    [Fact]
    public void StepUp_MatchesMatrix()
        => PermissionCatalog.All.Where(p => p.RequiresStepUp).Select(p => p.Code).ShouldBe(
            [PermissionCodes.InventoryCostCorrect, PermissionCodes.InventoryReconcile, PermissionCodes.UsersManage,
             PermissionCodes.RolesManage, PermissionCodes.SettingsManage, PermissionCodes.BackupRestore,
             PermissionCodes.LicenseManage, PermissionCodes.DataExport],
            ignoreOrder: true);

    [Fact]
    public void Cashier_DefaultSet_MatchesMatrix()
        => PermissionCatalog.DefaultPermissionsFor(SystemRole.Cashier).ShouldBe(
            [PermissionCodes.SalesCreate, PermissionCodes.SalesDiscountApply, PermissionCodes.SalesView, PermissionCodes.ProductsView,
             PermissionCodes.InventoryView, PermissionCodes.CustomersView, PermissionCodes.CustomersManage,
             PermissionCodes.CashSessionOpen, PermissionCodes.CashSessionClose, PermissionCodes.CashSessionView],
            ignoreOrder: true);

    [Fact]
    public void Manager_LacksOnlyOwnerReservedPermissions()
    {
        var manager = PermissionCatalog.DefaultPermissionsFor(SystemRole.Manager);
        var missing = PermissionCatalog.All.Where(p => !manager.Contains(p.Code)).ToList();

        missing.ShouldAllBe(p => p.IsOwnerReserved);
    }
}
