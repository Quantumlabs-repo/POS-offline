using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;

namespace YourPOS.Application.Inventory;

/// <summary>
/// U14: the audited Owner-only average-cost correction. Locks the ONE inventory row, then loads the product (lock before
/// load), sets the average and audits <c>product.cost_corrected</c>. No stock movement; nothing else changes.
/// </summary>
internal sealed class CorrectAverageCostHandler(
    IInventoryRepository inventory,
    IProductRepository products,
    IAuditTrail audit,
    IClock clock) : ICommandHandler<CorrectAverageCostCommand, AverageCostCorrection>
{
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IProductRepository _products = products;
    private readonly IAuditTrail _audit = audit;
    private readonly IClock _clock = clock;

    public async Task<Result<AverageCostCorrection>> HandleAsync(CorrectAverageCostCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        var items = await _inventory.GetForUpdateAsync([command.ProductId], ct).ConfigureAwait(false);
        var product = await _products.GetAsync(command.ProductId, ct).ConfigureAwait(false);
        if (product is null)
        {
            return InventoryInput.ProductNotFound;
        }

        var item = items.FirstOrDefault(row => row.ProductId == command.ProductId);
        if (item is null)
        {
            return InventoryInput.StockRecordMissing;
        }

        var corrected = product.CorrectAverageCost(command.NewAverageCost, _clock.UtcNow);
        if (corrected.IsFailure)
        {
            return corrected.Error.ToError();
        }

        var change = corrected.Value;
        var reason = command.Reason.Trim();
        _audit.Stage(new AuditEntry(
            StockAuditEvents.ProductCostCorrected,
            AuditEntityTypes.Product,
            product.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["productId"] = product.Id,
                ["oldAverageCost"] = change.OldAverageCost.Amount,
                ["newAverageCost"] = change.NewAverageCost.Amount,
                ["quantityOnHand"] = item.QuantityOnHand.Value,
                ["reason"] = reason,
            }));

        return Result.Success(new AverageCostCorrection(
            product.Id,
            change.OldAverageCost.Amount,
            change.NewAverageCost.Amount,
            item.QuantityOnHand.Value));
    }
}
