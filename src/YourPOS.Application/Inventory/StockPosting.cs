using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;

namespace YourPOS.Application.Inventory;

/// <summary>
/// One stock posting (P5-8): the movement type, its signed quantity, the cost basis for positive costed postings, the
/// source document line and the reason.
/// <para>
/// <paramref name="UnitCost"/> is REQUIRED for <c>PURCHASE</c> (line cost), <c>RETURN</c> (the original
/// <c>sale_items.unit_cost</c>) and <c>INITIAL_STOCK</c> (entered cost) — these are folded into the average — and must be
/// NULL for <c>SALE</c>, <c>ADJUSTMENT</c> and <c>DAMAGE</c>, whose basis is always the product's current average
/// (U7, DATABASE.md §7.5). Violations are programming errors and throw.
/// </para>
/// </summary>
public sealed record StockPostingLine(
    Guid ProductId,
    StockMovementType Type,
    Quantity SignedQuantity,
    Money? UnitCost,
    StockMovementSource Source,
    string? Reason = null);

/// <summary>A posted movement with the balance it started from and the average-cost effect (unchanged for non-costed types).</summary>
public sealed record PostedMovement(StockMovement Movement, Quantity QuantityBefore, AverageCostChange CostChange);

/// <summary>
/// The single reusable stock-posting path (ARCHITECTURE §3.2, DATABASE.md §7.2/§7.5; P5-8) for Phase 5 adjustments,
/// Phase 6 purchases, Phase 7 sales and Phase 10 returns, so no phase re-implements lock → apply → movement → average.
/// <para>Usage inside a [Transactional] handler, in the D2/U2 order:</para>
/// <code>
/// // (1) cash session FOR UPDATE, (2) advisory lock on the original sale (returns) — if the command needs them
/// var stock = await postings.LockAsync(productIds, ct);   // (3) inventory rows FOR UPDATE ascending, then products
/// // validate with stock.Products / stock.Items (prices, active flags, average cost snapshots)
/// var number = await numbers.NextAsync(kind, ct);         // (4) document counter, last
/// foreach (line) { var posted = stock.Post(new StockPostingLine(...), userId, allowNegativeSale, now); ... }
/// stock.StageCostChangeAudits("purchase", purchaseId);     // product.cost_changed, one per product actually changed
/// // the command's single SaveChanges (TransactionBehavior) persists items, movements, products and audit rows
/// </code>
/// </summary>
public interface IStockPostingService
{
    /// <summary>
    /// D2 step 3: locks the <c>inventory_items</c> rows of <paramref name="productIds"/> <c>FOR UPDATE</c> in ascending
    /// <c>product_id</c> order, THEN loads the products (so prices and <c>average_cost</c> are current, ARCHITECTURE §8
    /// "lock before load"). Must run inside the command transaction. Ids without a product or without an inventory row
    /// are absent from <see cref="StockPostingSession.Products"/> / <see cref="StockPostingSession.Items"/>.
    /// </summary>
    Task<StockPostingSession> LockAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct);
}

/// <summary>
/// The locked rows of one command (see <see cref="IStockPostingService"/>). Not thread-safe; lives for one handler call.
/// </summary>
public sealed class StockPostingSession
{
    private readonly IInventoryRepository _inventory;
    private readonly IAuditTrail _audit;
    private readonly Dictionary<Guid, AverageCostChange> _netCostChanges = [];

    internal StockPostingSession(
        IReadOnlyDictionary<Guid, InventoryItem> items,
        IReadOnlyDictionary<Guid, Product> products,
        IInventoryRepository inventory,
        IAuditTrail audit)
    {
        Items = items;
        Products = products;
        _inventory = inventory;
        _audit = audit;
    }

    /// <summary>The locked, EF-tracked stock rows by product id.</summary>
    public IReadOnlyDictionary<Guid, InventoryItem> Items { get; }

    /// <summary>The products, loaded after the lock (current price and average cost), by id.</summary>
    public IReadOnlyDictionary<Guid, Product> Products { get; }

    /// <summary>
    /// Posts one movement: checks whole quantities for <c>EACH</c> products, applies it to the locked row
    /// (<see cref="InventoryItem.Apply"/>: sign, source, reason and D3 rules), folds a positive costed posting into the
    /// product's average using the balance BEFORE the movement (U7), and stages the ledger row. Several lines of the same
    /// product fold sequentially in call order. Expected failures (D3, reason, whole quantity, missing rows) return a
    /// <see cref="DomainResult"/> failure and change nothing.
    /// </summary>
    public DomainResult<PostedMovement> Post(StockPostingLine line, Guid userId, bool allowNegativeSale, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!Products.TryGetValue(line.ProductId, out var product))
        {
            return DomainResult<PostedMovement>.Failure(CatalogErrors.ProductNotFound);
        }

        if (!Items.TryGetValue(line.ProductId, out var item))
        {
            return DomainResult<PostedMovement>.Failure(InventoryErrors.StockRecordMissing);
        }

        var costed = IsCostedPosting(line.Type);
        if (costed && line.UnitCost is null)
        {
            throw new ArgumentException($"A {line.Type} posting needs its unit cost (U7).", nameof(line));
        }

        if (!costed && line.UnitCost is not null)
        {
            throw new ArgumentException($"A {line.Type} posting is valued at the current average cost; pass no unit cost.", nameof(line));
        }

        if (product.SaleUnit == SaleUnit.Each && !line.SignedQuantity.IsIntegral)
        {
            return DomainResult<PostedMovement>.Failure(InventoryErrors.QuantityMustBeIntegral);
        }

        var costBasis = line.UnitCost ?? product.AverageCost;
        var before = item.QuantityOnHand;
        var applied = item.Apply(line.Type, line.SignedQuantity, costBasis, line.Source, userId, line.Reason, allowNegativeSale, now);
        if (applied.IsFailure)
        {
            return DomainResult<PostedMovement>.Failure(applied.Error);
        }

        var change = costed
            ? product.FoldIntoAverageCost(before, line.SignedQuantity, costBasis, now)
            : new AverageCostChange(product.AverageCost, product.AverageCost);
        if (change.IsChanged)
        {
            _netCostChanges[product.Id] = _netCostChanges.TryGetValue(product.Id, out var first)
                ? first with { NewAverageCost = change.NewAverageCost }
                : change;
        }

        _inventory.AddMovement(applied.Value);
        return DomainResult<PostedMovement>.Success(new PostedMovement(applied.Value, before, change));
    }

    /// <summary>
    /// Stages one <c>product.cost_changed</c> audit row per product whose average changed in this session (from its first
    /// old value to its last new value; a net no-change writes nothing): <c>{productId, oldCost, newCost, source,
    /// sourceId}</c> (ARCHITECTURE §3.2, DATABASE.md §7.5). <paramref name="source"/> is <c>initial_stock</c>,
    /// <c>purchase</c> or <c>return</c>. Returns the number of rows staged.
    /// </summary>
    public int StageCostChangeAudits(string source, Guid? sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var staged = 0;
        foreach (var (productId, change) in _netCostChanges.OrderBy(pair => pair.Key))
        {
            if (!change.IsChanged)
            {
                continue;
            }

            _audit.Stage(new AuditEntry(
                StockAuditEvents.ProductCostChanged,
                AuditEntityTypes.Product,
                productId.ToString(),
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["productId"] = productId,
                    ["oldCost"] = change.OldAverageCost.Amount,
                    ["newCost"] = change.NewAverageCost.Amount,
                    ["source"] = source,
                    ["sourceId"] = sourceId,
                }));
            staged++;
        }

        _netCostChanges.Clear();
        return staged;
    }

    /// <summary>The positive costed postings that fold into the average (U7).</summary>
    public static bool IsCostedPosting(StockMovementType type)
        => type is StockMovementType.Purchase or StockMovementType.Return or StockMovementType.InitialStock;
}

/// <summary>Default <see cref="IStockPostingService"/> over the scoped repositories.</summary>
internal sealed class StockPostingService(IInventoryRepository inventory, IProductRepository products, IAuditTrail audit) : IStockPostingService
{
    private readonly IInventoryRepository _inventory = inventory;
    private readonly IProductRepository _products = products;
    private readonly IAuditTrail _audit = audit;

    public async Task<StockPostingSession> LockAsync(IReadOnlyCollection<Guid> productIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        var items = await _inventory.GetForUpdateAsync(productIds, ct).ConfigureAwait(false);
        var products = await _products.GetManyAsync(productIds, ct).ConfigureAwait(false);
        return new StockPostingSession(
            items.ToDictionary(item => item.ProductId),
            products.ToDictionary(product => product.Id),
            _inventory,
            _audit);
    }
}

/// <summary>Audit event codes of the catalog and inventory modules (<c>entity.past_tense_action</c>, DATABASE.md §3.10).</summary>
public static class StockAuditEvents
{
    public const string ProductCreated = "product.created";
    public const string ProductUpdated = "product.updated";
    public const string ProductPriceChanged = "product.price_changed";
    public const string ProductActivated = "product.activated";
    public const string ProductDeactivated = "product.deactivated";
    public const string ProductBarcodeAdded = "product.barcode_added";
    public const string ProductBarcodeRemoved = "product.barcode_removed";
    public const string ProductCostChanged = "product.cost_changed";
    public const string ProductCostCorrected = "product.cost_corrected";
    public const string CategoryCreated = "category.created";
    public const string CategoryUpdated = "category.updated";
    public const string CategoryActivated = "category.activated";
    public const string CategoryDeactivated = "category.deactivated";
    public const string StockAdjusted = "stock.adjusted";
    public const string InventoryCacheRebuilt = "inventory.cache_rebuilt";
}

/// <summary><c>audit_logs.entity_type</c> values used by these modules.</summary>
public static class AuditEntityTypes
{
    public const string Product = "Product";
    public const string Category = "Category";
    public const string StockMovement = "StockMovement";
}
