using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Catalog;

/// <summary>
/// Adds a normalized barcode under the product's inventory row lock (P5-4). Store-wide uniqueness is checked here and
/// backstopped by <c>ux_barcodes_code</c>.
/// </summary>
internal sealed class AddBarcodeHandler(
    IProductRepository products,
    IInventoryRepository inventory,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<AddBarcodeCommand, Unit>
{
    private readonly IProductRepository _products = products;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(AddBarcodeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var code = BarcodeValue.Parse(command.Code);
        var (product, _) = await CatalogInput.LockAndLoadProductAsync(_inventory, _products, command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return CatalogFailures.ProductNotFound;
        }

        if (product.Barcodes.Any(barcode => barcode.Code == code)
            || await _products.BarcodeExistsAsync(code, ct).ConfigureAwait(false))
        {
            return CatalogFailures.DuplicateBarcode;
        }

        var added = product.AddBarcode(code, _clock.UtcNow);
        if (added.IsFailure)
        {
            return added.Error.Code == CatalogErrors.DuplicateBarcode
                ? added.Error.ToError(ErrorCategory.Conflict)
                : added.Error.ToError();
        }

        _audit.Stage(new AuditEntry(
            StockAuditEvents.ProductBarcodeAdded,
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
