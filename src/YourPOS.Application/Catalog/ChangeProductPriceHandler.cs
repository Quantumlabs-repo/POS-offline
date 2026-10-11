using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Common;

namespace YourPOS.Application.Catalog;

/// <summary>Changes the selling price under the product's inventory row lock (P5-4); the same price is a no-op.</summary>
internal sealed class ChangeProductPriceHandler(
    IProductRepository products,
    IInventoryRepository inventory,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<ChangeProductPriceCommand, Unit>
{
    private readonly IProductRepository _products = products;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<Unit>> HandleAsync(ChangeProductPriceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var (product, _) = await CatalogInput.LockAndLoadProductAsync(_inventory, _products, command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return CatalogFailures.ProductNotFound;
        }

        var newPrice = new Money(command.NewSalePrice);
        if (newPrice == product.SalePrice)
        {
            return Result.Success(Unit.Value);
        }

        var oldPrice = product.SalePrice;
        product.ChangeSalePrice(newPrice, _clock.UtcNow);
        _audit.Stage(new AuditEntry(
            StockAuditEvents.ProductPriceChanged,
            AuditEntityTypes.Product,
            product.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["productId"] = product.Id,
                ["oldPrice"] = oldPrice.Amount,
                ["newPrice"] = newPrice.Amount,
            }));

        return Result.Success(Unit.Value);
    }
}
