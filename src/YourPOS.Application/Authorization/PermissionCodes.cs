namespace YourPOS.Application.Authorization;

/// <summary>Every permission code of the canonical matrix (SECURITY.md §7.2). Use these in [RequiresPermission].</summary>
public static class PermissionCodes
{
    public const string SalesCreate = "sales.create";
    public const string SalesDiscountApply = "sales.discount.apply";
    public const string SalesDiscountOverride = "sales.discount.override";
    public const string SalesReceiptReprint = "sales.receipt.reprint";
    public const string SalesView = "sales.view";
    public const string SalesDraftVoid = "sales.draft.void";
    public const string ReturnsCreate = "returns.create";
    public const string ReturnsView = "returns.view";
    public const string ProductsView = "products.view";
    public const string ProductsManage = "products.manage";
    public const string CategoriesManage = "categories.manage";
    public const string InventoryView = "inventory.view";
    public const string InventoryAdjust = "inventory.adjust";
    public const string InventoryCostCorrect = "inventory.cost.correct";
    public const string InventoryReconcile = "inventory.reconcile";
    public const string SuppliersManage = "suppliers.manage";
    public const string PurchasesCreate = "purchases.create";
    public const string PurchasesView = "purchases.view";
    public const string CustomersView = "customers.view";
    public const string CustomersManage = "customers.manage";
    public const string ExpensesCreate = "expenses.create";
    public const string ExpensesView = "expenses.view";
    public const string ExpensesVoid = "expenses.void";
    public const string ExpensesCategoriesManage = "expenses.categories.manage";
    public const string CashSessionOpen = "cash.session.open";
    public const string CashSessionClose = "cash.session.close";
    public const string CashMovementCreate = "cash.movement.create";
    public const string CashDrawerOpen = "cash.drawer.open";
    public const string CashSessionView = "cash.session.view";
    public const string ReportsView = "reports.view";
    public const string ReportsProfitView = "reports.profit.view";
    public const string DashboardView = "dashboard.view";
    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";
    public const string SettingsManage = "settings.manage";
    public const string SettingsDeviceManage = "settings.device.manage";
    public const string AuditView = "audit.view";
    public const string BackupCreate = "backup.create";
    public const string BackupRestore = "backup.restore";
    public const string LicenseView = "license.view";
    public const string LicenseManage = "license.manage";
    public const string DataExport = "data.export";
}
