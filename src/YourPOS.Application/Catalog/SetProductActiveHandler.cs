using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Catalog;

/// <summary>Activates or deactivates a product under its inventory row lock (P5-4); already in that state → no-op.</summary>
internal sealed class SetProductActiveHandler(
    IProductRepository products,
    IInventoryRepository inventory,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<SetProductActiveCommand, Unit>
{
    private readonly IProductRepository _products = products;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(SetProductActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (product, _) = await CatalogInput.LockAndLoadProductAsync(_inventory, _products, command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return CatalogFailures.ProductNotFound;
        }

        if (product.IsActive == command.IsActive)
        {
            return Result.Success(Unit.Value);
        }

        var now = _clock.UtcNow;
        if (command.IsActive)
        {
            product.Activate(now);
        }
        else
        {
            product.Deactivate(now);
        }

        _audit.Stage(new AuditEntry(
            command.IsActive ? StockAuditEvents.ProductActivated : StockAuditEvents.ProductDeactivated,
            AuditEntityTypes.Product,
            product.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["productId"] = product.Id }));

        return Result.Success(Unit.Value);
    }
}
