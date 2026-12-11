using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Catalog;

/// <summary>
/// Creates a product with its zero-stock inventory row and barcodes (ARCHITECTURE §3.1). The rows are new, so no
/// inventory lock is needed. Uniqueness is checked here and backstopped by <c>ux_products_sku_ci</c> / <c>ux_barcodes_code</c>.
/// </summary>
internal sealed class CreateProductHandler(
    IProductRepository products,
    ICategoryRepository categories,
    IInventoryRepository inventory,
    IStoreSettings settings,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<CreateProductCommand, Guid>
{
    private readonly IProductRepository _products = products;
    private readonly ICategoryRepository _categories = categories;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IStoreSettings _settings = settings;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Guid>> HandleAsync(CreateProductCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.CategoryId is { } categoryId
            && await CatalogInput.CheckAssignableCategoryAsync(_categories, categoryId, ct).ConfigureAwait(false) is { } categoryError)
        {
            return categoryError;
        }

        var sku = CatalogInput.ParseSku(command.Sku);
        if (sku is { } newSku && await _products.SkuExistsAsync(newSku, null, ct).ConfigureAwait(false))
        {
            return CatalogFailures.DuplicateSku;
        }

        var barcodes = new List<BarcodeValue>();
        foreach (var code in command.Barcodes ?? [])
        {
            var barcode = BarcodeValue.Parse(code);
            if (barcodes.Contains(barcode) || await _products.BarcodeExistsAsync(barcode, ct).ConfigureAwait(false))
            {
                return CatalogFailures.DuplicateBarcode;
            }

            barcodes.Add(barcode);
        }

        var taxRate = command.TaxRatePercent is { } rate
            ? new Percentage(rate)
            : (await _settings.GetTaxDefaultsAsync(ct).ConfigureAwait(false)).DefaultRate;
        var minStock = command.MinStock is { } min ? new Quantity(min) : (Quantity?)null;

        var now = _clock.UtcNow;
        var product = Product.Create(command.Name, sku, command.CategoryId, command.SaleUnit, new Money(command.SalePrice), taxRate, minStock, now);
        foreach (var barcode in barcodes)
        {
            var added = product.AddBarcode(barcode, now);
            if (added.IsFailure)
            {
                return added.Error.ToError();
            }
        }

        _products.Add(product);
        _inventory.Add(InventoryItem.Create(product.Id, now));

        _audit.Stage(new AuditEntry(
            StockAuditEvents.ProductCreated,
            AuditEntityTypes.Product,
            product.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["productId"] = product.Id,
                ["name"] = product.Name,
                ["sku"] = product.Sku?.Value,
                ["categoryId"] = product.CategoryId,
                ["saleUnit"] = EnumCode.ToCode(product.SaleUnit),
                ["salePrice"] = product.SalePrice.Amount,
                ["taxRatePercent"] = product.TaxRate.Value,
                ["minStock"] = product.MinStock?.Value,
                ["barcodes"] = barcodes.Select(barcode => barcode.Value).ToArray(),
            }));

        return Result.Success(product.Id);
    }
}
