using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

// Category commands (ARCHITECTURE §3.1, LICENSING.md §6.2: categories.manage, Blocked in Restricted/Invalid).
// Names are unique case-insensitively (ux_categories_name_ci); the handler checks first.

/// <summary>Creates an active category (name 1–100 after trimming). Audit <c>category.created</c>. Returns the id.</summary>
[RequiresPermission(PermissionCodes.CategoriesManage)]
[Transactional]
public sealed record CreateCategoryCommand(string Name) : ICommand<Guid>;

/// <summary>Renames a category. Audit <c>category.updated</c> {categoryId, oldName, newName}; same name → no-op.</summary>
[RequiresPermission(PermissionCodes.CategoriesManage)]
[Transactional]
public sealed record UpdateCategoryCommand(Guid CategoryId, string Name) : ICommand<Unit>;

/// <summary>
/// Activates or deactivates a category. Deactivating keeps its products (they stay in it); new products cannot be put in
/// an inactive category. Audit <c>category.activated</c> / <c>category.deactivated</c>; already in that state → no-op.
/// </summary>
[RequiresPermission(PermissionCodes.CategoriesManage)]
[Transactional]
public sealed record SetCategoryActiveCommand(Guid CategoryId, bool IsActive) : ICommand<Unit>;
