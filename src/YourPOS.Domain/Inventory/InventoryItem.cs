using YourPOS.Domain.Common;

namespace YourPOS.Domain.Inventory;

/// <summary>
/// The maintained stock cache of one product (DATABASE §3.2 <c>inventory_items</c>, keyed by <see cref="ProductId"/>).
/// <see cref="QuantityOnHand"/> changes only through <see cref="Apply"/> (one ledger movement each) and the audited
/// <see cref="RebuildCache"/>. The handler loads the row <c>FOR UPDATE</c> first (D2 step 3).
/// </summary>
public sealed class InventoryItem
{
    private InventoryItem()
    {
    }

    public Guid ProductId { get; private set; }

    public Quantity QuantityOnHand { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Created with the product, in the same transaction, at zero stock.</summary>
    public static InventoryItem Create(Guid productId, DateTimeOffset now) => new()
    {
        ProductId = Ensure.NotEmpty(productId),
        QuantityOnHand = Quantity.Zero,
        UpdatedAt = Ensure.Utc(now),
    };

    /// <summary>
    /// Posts one movement (ARCHITECTURE §3.2, DATABASE §7). Contract violations throw: a zero or wrongly signed
    /// quantity, a source that does not match the type, a negative unit cost, an empty user id, a non-UTC instant.
    /// Expected failures: a missing or over-long reason for <c>ADJUSTMENT</c>/<c>DAMAGE</c>, and the negative-stock
    /// rule D3 (a <c>SALE</c> may go below zero only when <paramref name="allowNegativeSale"/>; an <c>ADJUSTMENT</c> or
    /// <c>DAMAGE</c> may never leave the balance below zero). The "<c>INITIAL_STOCK</c> only while no movements exist"
    /// rule needs the ledger and is checked by the handler under the same row lock.
    /// </summary>
    public DomainResult<StockMovement> Apply(
        StockMovementType type,
        Quantity signedQty,
        Money unitCost,
        StockMovementSource source,
        Guid userId,
        string? reason,
        bool allowNegativeSale,
        DateTimeOffset now)
    {
        Ensure.Defined(type);
        Ensure.NotEmpty(userId);
        Ensure.Utc(now);

        if (!HasValidSign(type, signedQty))
        {
            throw new ArgumentOutOfRangeException(nameof(signedQty), signedQty, $"Quantity sign does not match movement type {type}.");
        }

        if (!source.Matches(type))
        {
            throw new ArgumentException($"Source does not match movement type {type}.", nameof(source));
        }

        if (unitCost.IsNegative)
        {
            throw new ArgumentOutOfRangeException(nameof(unitCost), unitCost, "Unit cost must not be negative.");
        }

        var normalizedReason = TextRules.NullIfBlank(reason);
        if (normalizedReason is null && type is StockMovementType.Adjustment or StockMovementType.Damage)
        {
            return DomainResult<StockMovement>.Failure(InventoryErrors.ReasonRequired);
        }

        if (normalizedReason is { Length: > StockMovement.ReasonMaxLength })
        {
            return DomainResult<StockMovement>.Failure(InventoryErrors.ReasonTooLong);
        }

        var quantityAfter = QuantityOnHand + signedQty;
        if (quantityAfter.IsNegative && ForbidsNegativeBalance(type, signedQty, allowNegativeSale))
        {
            return DomainResult<StockMovement>.Failure(DomainError.Create(
                InventoryErrors.NegativeStockNotAllowed,
                new Dictionary<string, object>
                {
                    ["productId"] = ProductId,
                    ["quantityOnHand"] = QuantityOnHand.Value,
                    ["quantityChange"] = signedQty.Value,
                }));
        }

        var movement = new StockMovement(ProductId, type, signedQty, quantityAfter, unitCost, source, normalizedReason, userId, now);
        QuantityOnHand = quantityAfter;
        UpdatedAt = now;
        return DomainResult<StockMovement>.Success(movement);
    }

    /// <summary>
    /// Resets the cache to the ledger sum (<c>RebuildInventoryCacheCommand</c>, DATABASE §7.4); writes no movement.
    /// Returns the previous cached quantity for the audit row.
    /// </summary>
    public Quantity RebuildCache(Quantity ledgerSum, DateTimeOffset now)
    {
        Ensure.Utc(now);
        var previous = QuantityOnHand;
        QuantityOnHand = ledgerSum;
        UpdatedAt = now;
        return previous;
    }

    private static bool HasValidSign(StockMovementType type, Quantity quantity) => type switch
    {
        StockMovementType.Sale or StockMovementType.Damage => quantity.IsNegative,
        StockMovementType.Purchase or StockMovementType.Return or StockMovementType.InitialStock => quantity.IsPositive,
        _ => !quantity.IsZero,
    };

    /// <summary>
    /// D3: the setting governs SALE only; a stock-REDUCING ADJUSTMENT or DAMAGE may never end below zero. A positive
    /// ADJUSTMENT that leaves an already negative balance still negative (e.g. -5 → -3) moves toward the truth and is
    /// allowed (Project Lead ruling, Phase 2).
    /// </summary>
    private static bool ForbidsNegativeBalance(StockMovementType type, Quantity signedQty, bool allowNegativeSale) => type switch
    {
        StockMovementType.Sale => !allowNegativeSale,
        StockMovementType.Adjustment or StockMovementType.Damage => signedQty.IsNegative,
        _ => false,
    };
}
