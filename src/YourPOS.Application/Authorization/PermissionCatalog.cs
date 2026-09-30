using System.Collections.Frozen;
using static YourPOS.Application.Authorization.PermissionCodes;

namespace YourPOS.Application.Authorization;

/// <summary>The three seeded system roles (SECURITY.md §7.3).</summary>
public enum SystemRole
{
    Owner,
    Manager,
    Cashier,
}

/// <summary>One row of the SECURITY.md §7.2 matrix.</summary>
/// <param name="Code">The permission code, for example <c>sales.create</c>.</param>
/// <param name="DefaultRoles">Roles granted the permission by default (✓ cells).</param>
/// <param name="IsOverrideEligible">"O": a user lacking it can get a one-time manager override (§6.5).</param>
/// <param name="RequiresStepUp">"S": holders must re-enter their password for the high-impact action (§6.5).</param>
/// <param name="IsOwnerReserved">Can never be granted to another role (§7.3; plus <c>inventory.cost.correct</c>, matrix note).</param>
public sealed record PermissionDefinition(
    string Code,
    IReadOnlySet<SystemRole> DefaultRoles,
    bool IsOverrideEligible,
    bool RequiresStepUp,
    bool IsOwnerReserved);

/// <summary>
/// The canonical V1 permission list with default role grants (SECURITY.md §7.2, the single source; DATABASE.md §10
/// seeds exactly these codes in Phase 2). The Owner role always holds every permission.
/// </summary>
public static class PermissionCatalog
{
    private const SystemRole O = SystemRole.Owner;
    private const SystemRole M = SystemRole.Manager;
    private const SystemRole C = SystemRole.Cashier;

    private static readonly PermissionDefinition[] Definitions =
    [
        Define(SalesCreate, [O, M, C]),
        Define(SalesDiscountApply, [O, M, C]),
        Define(SalesDiscountOverride, [O, M], overrideEligible: true),
        Define(SalesReceiptReprint, [O, M], overrideEligible: true),
        Define(SalesView, [O, M, C]),
        Define(SalesDraftVoid, [O, M], overrideEligible: true),
        Define(ReturnsCreate, [O, M], overrideEligible: true),
        Define(ReturnsView, [O, M]),
        Define(ProductsView, [O, M, C]),
        Define(ProductsManage, [O, M]),
        Define(CategoriesManage, [O, M]),
        Define(InventoryView, [O, M, C]),
        Define(InventoryAdjust, [O, M]),
        Define(InventoryCostCorrect, [O], stepUp: true, ownerReserved: true),
        Define(InventoryReconcile, [O], stepUp: true, ownerReserved: true),
        Define(SuppliersManage, [O, M]),
        Define(PurchasesCreate, [O, M]),
        Define(PurchasesView, [O, M]),
        Define(CustomersView, [O, M, C]),
        Define(CustomersManage, [O, M, C]),
        Define(ExpensesCreate, [O, M]),
        Define(ExpensesView, [O, M]),
        Define(ExpensesVoid, [O, M]),
        Define(ExpensesCategoriesManage, [O, M]),
        Define(CashSessionOpen, [O, M, C]),
        Define(CashSessionClose, [O, M, C]),
        Define(CashMovementCreate, [O, M], overrideEligible: true),
        Define(CashDrawerOpen, [O, M], overrideEligible: true),
        Define(CashSessionView, [O, M, C]),
        Define(ReportsView, [O, M]),
        Define(ReportsProfitView, [O, M]),
        Define(DashboardView, [O, M]),
        Define(UsersManage, [O, M], stepUp: true),
        Define(RolesManage, [O], stepUp: true, ownerReserved: true),
        Define(SettingsManage, [O], stepUp: true, ownerReserved: true),
        Define(SettingsDeviceManage, [O, M]),
        Define(AuditView, [O, M]),
        Define(BackupCreate, [O, M]),
        Define(BackupRestore, [O], stepUp: true, ownerReserved: true),
        Define(LicenseView, [O, M]),
        Define(LicenseManage, [O], stepUp: true, ownerReserved: true),
        Define(DataExport, [O, M], stepUp: true),
    ];

    private static readonly FrozenDictionary<string, PermissionDefinition> ByCode =
        Definitions.ToFrozenDictionary(d => d.Code, StringComparer.Ordinal);

    public static IReadOnlyList<PermissionDefinition> All => Definitions;

    public static bool IsKnown(string code) => ByCode.ContainsKey(code);

    public static PermissionDefinition? Find(string code) => ByCode.GetValueOrDefault(code);

    public static bool IsOverrideEligible(string code) => Find(code)?.IsOverrideEligible == true;

    public static bool RequiresStepUp(string code) => Find(code)?.RequiresStepUp == true;

    /// <summary>The default permission set of <paramref name="role"/> (the seed for Phase 2).</summary>
    public static IReadOnlySet<string> DefaultPermissionsFor(SystemRole role)
        => Definitions.Where(d => d.DefaultRoles.Contains(role)).Select(d => d.Code).ToHashSet(StringComparer.Ordinal);

    private static PermissionDefinition Define(
        string code, SystemRole[] roles, bool overrideEligible = false, bool stepUp = false, bool ownerReserved = false)
        => new(code, roles.ToFrozenSet(), overrideEligible, stepUp, ownerReserved);
}
