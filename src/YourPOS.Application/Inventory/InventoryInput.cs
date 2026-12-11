using YourPOS.Application.Abstractions;
using YourPOS.Application.Common;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Inventory;

/// <summary>Shared limits and handler-level failures of the inventory module (ARCHITECTURE §13.1).</summary>
internal static class InventoryInput
{
    /// <summary>Upper bound of explicit product ids for one <see cref="RebuildInventoryCacheCommand"/>.</summary>
    public const int MaxRebuildProductIds = 10_000;

    public const int CorrectionReasonMinLength = 3;

    public const int CorrectionReasonMaxLength = 200;

    public static Error ProductNotFound => Error.Create(ErrorCategory.NotFound, CatalogErrors.ProductNotFound);

    public static Error StockRecordMissing => Error.Create(ErrorCategory.BusinessRule, InventoryErrors.StockRecordMissing);

    public static Error NotAuthenticated => Error.Create(ErrorCategory.Forbidden, ErrorCodes.NotAuthenticated);

    /// <summary>The acting user's id (the pipeline guarantees an authenticated user for permission commands).</summary>
    public static bool TryGetUserId(ICurrentUser currentUser, out Guid userId)
    {
        userId = currentUser.UserId ?? Guid.Empty;
        return userId != Guid.Empty;
    }
}
