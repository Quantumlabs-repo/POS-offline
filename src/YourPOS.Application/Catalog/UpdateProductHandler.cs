using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Catalog;

/// <summary>
/// Edits the descriptive product fields (never price, activation, barcodes or cost). Lock before load (P5-4). Every
/// check runs before the first change; only the fields that actually differ are applied and audited.
/// </summary>
internal sealed class UpdateProductHandler(
    IProductRepository products,
    ICategoryRepository categories,
    IInventoryRepository inventory,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<UpdateProductCommand, Unit>
{
    private readonly IProductRepository _products = products;
    private readonly ICategoryRepository _categories = categories;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(UpdateProductCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (product, item) = await CatalogInput.LockAndLoadProductAsync(_inventory, _products, command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return CatalogFailures.ProductNotFound;
        }

        var name = command.Name.Trim();
        var sku = CatalogInput.ParseSku(command.Sku);
        var taxRate = new Percentage(command.TaxRatePercent);
        var minStock = command.MinStock is { } min ? new Quantity(min) : (Quantity?)null;

        var nameChanged = !string.Equals(name, product.Name, StringComparison.Ordinal);
        var skuChanged = sku != product.Sku;
        var categoryChanged = command.CategoryId != product.CategoryId;
        var saleUnitChanged = command.SaleUnit != product.SaleUnit;
        var taxRateChanged = taxRate != product.TaxRate;
        var minStockChanged = minStock != product.MinStock;

        if (categoryChanged
            && command.CategoryId is { } categoryId
            && await CatalogInput.CheckAssignableCategoryAsync(_categories, categoryId, ct).ConfigureAwait(false) is { } categoryError)
        {
            return categoryError;
        }

        if (skuChanged && sku is { } newSku && await _products.SkuExistsAsync(newSku, product.Id, ct).ConfigureAwait(false))
        {
            return CatalogFailures.DuplicateSku;
        }

        if (saleUnitChanged && command.SaleUnit == SaleUnit.Each)
        {
            if (item is null)
            {
                return Error.Create(ErrorCategory.BusinessRule, InventoryErrors.StockRecordMissing);
            }

            if (!item.QuantityOnHand.IsIntegral)
            {
                return Error.Create(ErrorCategory.BusinessRule, InventoryErrors.QuantityMustBeIntegral);
            }
        }

        var now = _clock.UtcNow;
        var changes = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (nameChanged)
        {
            changes["name"] = Change(product.Name, name);
            product.Rename(name, now);
        }

        if (skuChanged)
        {
            changes["sku"] = Change(product.Sku?.Value, sku?.Value);
            product.ChangeSku(sku, now);
        }

        if (categoryChanged)
        {
            changes["categoryId"] = Change(product.CategoryId, command.CategoryId);
            product.ChangeCategory(command.CategoryId, now);
        }

        if (saleUnitChanged)
        {
            changes["saleUnit"] = Change(EnumCode.ToCode(product.SaleUnit), EnumCode.ToCode(command.SaleUnit));
            product.ChangeSaleUnit(command.SaleUnit, now);
        }

        if (taxRateChanged)
        {
            changes["taxRatePercent"] = Change(product.TaxRate.Value, taxRate.Value);
            product.ChangeTaxRate(taxRate, now);
        }

        if (minStockChanged)
        {
            changes["minStock"] = Change(product.MinStock?.Value, minStock?.Value);
            product.ChangeMinStock(minStock, now);
        }

        if (changes.Count > 0)
        {
            _audit.Stage(new AuditEntry(
                StockAuditEvents.ProductUpdated,
                AuditEntityTypes.Product,
                product.Id.ToString(),
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["productId"] = product.Id,
                    ["changes"] = changes,
                }));
        }

        return Result.Success(Unit.Value);
    }

    private static Dictionary<string, object?> Change(object? oldValue, object? newValue)
        => new(StringComparer.Ordinal) { ["old"] = oldValue, ["new"] = newValue };
}
