using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Catalog;

/// <summary>Removes a barcode from the product under its inventory row lock (P5-4).</summary>
internal sealed class RemoveBarcodeHandler(
    IProductRepository products,
    IInventoryRepository inventory,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<RemoveBarcodeCommand, Unit>
{
    private readonly IProductRepository _products = products;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(RemoveBarcodeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var code = BarcodeValue.Parse(command.Code);
        var (product, _) = await CatalogInput.LockAndLoadProductAsync(_inventory, _products, command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return CatalogFailures.ProductNotFound;
        }

        var removed = product.RemoveBarcode(code, _clock.UtcNow);
        if (removed.IsFailure)
        {
            return removed.Error.ToError(removed.Error.Code == CatalogErrors.BarcodeNotFound ? ErrorCategory.NotFound : ErrorCategory.BusinessRule);
        }

        _audit.Stage(new AuditEntry(
            StockAuditEvents.ProductBarcodeRemoved,
            AuditEntityTypes.Product,
            product.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["productId"] = product.Id,
                ["barcode"] = code.Value,
            }));

        return Result.Success(Unit.Value);
    }
}
