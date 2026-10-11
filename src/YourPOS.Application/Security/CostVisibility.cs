using YourPOS.Application.Abstractions;
using YourPOS.Application.Authorization;

namespace YourPOS.Application.Security;

/// <summary>
/// Who may see cost data (average cost, movement unit cost, stock value): SECURITY.md §7.2 "Cashier view excludes cost
/// price". Cost is shown to holders of <c>products.manage</c> or <c>reports.profit.view</c> (Owner, Manager by default);
/// queries omit it (null) for everyone else. Enforced in the Application query handlers, never only in the UI.
/// </summary>
public static class CostVisibility
{
    public static bool CanSeeCost(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.Has(PermissionCodes.ProductsManage) || user.Has(PermissionCodes.ReportsProfitView);
    }
}
