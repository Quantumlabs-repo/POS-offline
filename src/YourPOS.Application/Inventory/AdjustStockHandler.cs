using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Inventory;

/// <summary>
/// Manual stock change (ARCHITECTURE §3.2, DATABASE.md §7.2, P5-5): locks the inventory row (D2 step 3, then loads the
/// product), maps the kind to one movement and posts it through <see cref="StockPostingSession.Post"/>. A count equal to
/// the stock on hand posts nothing and writes no audit row.
/// </summary>
internal sealed class AdjustStockHandler(
    IStockPostingService postings,
    IInventoryRepository inventory,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock) : ICommandHandler<AdjustStockCommand, StockAdjustmentResult>
{
    private const string InitialStockCostSource = "initial_stock";

    private readonly IStockPostingService _postings = postings;
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IAuditTrail _audit = audit;
    private readonly ICurrentUser _currentUser = currentUser;
    private readonly IClock _clock = clock;

    public async Task<Result<StockAdjustmentResult>> HandleAsync(AdjustStockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!InventoryInput.TryGetUserId(_currentUser, out var userId))
        {
            return InventoryInput.NotAuthenticated;
        }

        var stock = await _postings.LockAsync([command.ProductId], ct).ConfigureAwait(false);
        if (!stock.Products.ContainsKey(command.ProductId))
        {
            return InventoryInput.ProductNotFound;
        }

        if (!stock.Items.TryGetValue(command.ProductId, out var item))
        {
            return InventoryInput.StockRecordMissing;
        }

        if (command.Kind == StockAdjustmentKind.InitialStock
            && await _inventory.HasMovementsAsync(command.ProductId, ct).ConfigureAwait(false))
        {
            return Error.Create(ErrorCategory.BusinessRule, InventoryErrors.InitialStockNotAllowed);
        }

        var quantity = new Quantity(command.Quantity);
        var (type, signedQuantity) = command.Kind switch
        {
            StockAdjustmentKind.InitialStock => (StockMovementType.InitialStock, quantity),
            StockAdjustmentKind.Increase => (StockMovementType.Adjustment, quantity),
            StockAdjustmentKind.Decrease => (StockMovementType.Adjustment, -quantity),
            StockAdjustmentKind.Damage => (StockMovementType.Damage, -quantity),
            StockAdjustmentKind.CountedQuantity => (StockMovementType.Adjustment, quantity - item.QuantityOnHand),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Kind, "Undefined stock adjustment kind."),
        };

        if (signedQuantity.IsZero)
        {
            var onHand = item.QuantityOnHand.Value;
            return Result.Success(new StockAdjustmentResult(null, onHand, 0m, onHand));
        }

        var unitCost = command.Kind == StockAdjustmentKind.InitialStock ? new Money(command.UnitCost!.Value) : (Money?)null;
        var reason = TextRules.NullIfBlank(command.Reason);
        var posted = stock.Post(
            new StockPostingLine(command.ProductId, type, signedQuantity, unitCost, StockMovementSource.None, reason),
            userId,
            allowNegativeSale: false,
            _clock.UtcNow);
        if (posted.IsFailure)
        {
            return posted.Error.ToError();
        }

        var movement = posted.Value.Movement;
        _audit.Stage(new AuditEntry(
            StockAuditEvents.StockAdjusted,
            AuditEntityTypes.StockMovement,
            movement.Id.ToString(),
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["productId"] = command.ProductId,
                ["movementId"] = movement.Id,
                ["movementType"] = EnumCode.ToCode(movement.MovementType),
                ["kind"] = command.Kind.ToString(),
                ["quantityChange"] = movement.QuantityChange.Value,
                ["quantityBefore"] = posted.Value.QuantityBefore.Value,
                ["quantityAfter"] = movement.QuantityAfter.Value,
                ["unitCost"] = movement.UnitCost.Amount,
                ["reason"] = movement.Reason,
            }));

        if (command.Kind == StockAdjustmentKind.InitialStock)
        {
            stock.StageCostChangeAudits(InitialStockCostSource, movement.Id);
        }

        return Result.Success(new StockAdjustmentResult(
            movement.Id,
            posted.Value.QuantityBefore.Value,
            movement.QuantityChange.Value,
            movement.QuantityAfter.Value));
    }
}
