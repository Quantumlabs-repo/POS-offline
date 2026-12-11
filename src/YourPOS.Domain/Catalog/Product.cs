using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Search;

namespace YourPOS.Domain.Catalog;

/// <summary>
/// A sellable product (DATABASE §3.1 <c>products</c>, ARCHITECTURE §3.1). Owns its <see cref="Barcode"/> children.
/// <see cref="SearchName"/> always equals <see cref="SearchTextNormalizer.Normalize"/> of <see cref="Name"/>.
/// <see cref="AverageCost"/> is the system-maintained moving weighted-average cost (U7): it starts at zero and changes
/// only through <see cref="FoldIntoAverageCost"/> (positive costed stock postings, under the inventory row lock) and the
/// audited Owner-only <see cref="CorrectAverageCost"/> (U14).
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 200;

    /// <summary>Upper bound of barcodes per product (a guard against runaway data entry, not a business rule).</summary>
    public const int MaxBarcodes = 32;

    private readonly List<Barcode> _barcodes = [];

    private Product()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string SearchName { get; private set; } = string.Empty;

    public Sku? Sku { get; private set; }

    public Guid? CategoryId { get; private set; }

    public SaleUnit SaleUnit { get; private set; }

    public Money SalePrice { get; private set; }

    public Money AverageCost { get; private set; }

    public Percentage TaxRate { get; private set; }

    /// <summary>Low-stock threshold (D11); null means the store default applies.</summary>
    public Quantity? MinStock { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<Barcode> Barcodes => _barcodes;

    public static Product Create(
        string name,
        Sku? sku,
        Guid? categoryId,
        SaleUnit saleUnit,
        Money salePrice,
        Percentage taxRate,
        Quantity? minStock,
        DateTimeOffset now)
    {
        Ensure.Utc(now);
        var product = new Product
        {
            Id = Guid.CreateVersion7(),
            Sku = sku,
            CategoryId = Ensure.NotEmpty(categoryId),
            SaleUnit = Ensure.Defined(saleUnit),
            SalePrice = NonNegative(salePrice),
            AverageCost = Money.Zero,
            TaxRate = taxRate,
            MinStock = NonNegative(minStock),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        product.SetName(name);
        return product;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        SetName(name);
        Touch(now);
    }

    public void ChangeSku(Sku? sku, DateTimeOffset now)
    {
        Sku = sku;
        Touch(now);
    }

    public void ChangeCategory(Guid? categoryId, DateTimeOffset now)
    {
        CategoryId = Ensure.NotEmpty(categoryId);
        Touch(now);
    }

    public void ChangeSaleUnit(SaleUnit saleUnit, DateTimeOffset now)
    {
        SaleUnit = Ensure.Defined(saleUnit);
        Touch(now);
    }

    public void ChangeSalePrice(Money salePrice, DateTimeOffset now)
    {
        SalePrice = NonNegative(salePrice);
        Touch(now);
    }

    public void ChangeTaxRate(Percentage taxRate, DateTimeOffset now)
    {
        TaxRate = taxRate;
        Touch(now);
    }

    public void ChangeMinStock(Quantity? minStock, DateTimeOffset now)
    {
        MinStock = NonNegative(minStock);
        Touch(now);
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        Touch(now);
    }

    /// <summary>
    /// Assigns a barcode. Duplicates within this product fail here; store-wide uniqueness is checked by the handler
    /// and backstopped by <c>ux_barcodes_code</c>.
    /// </summary>
    public DomainResult<Barcode> AddBarcode(BarcodeValue code, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(code.Value, nameof(code));
        Ensure.Utc(now);
        if (_barcodes.Exists(barcode => barcode.Code == code))
        {
            return DomainResult<Barcode>.Failure(CatalogErrors.DuplicateBarcode);
        }

        if (_barcodes.Count >= MaxBarcodes)
        {
            return DomainResult<Barcode>.Failure(CatalogErrors.TooManyBarcodes);
        }

        var barcode = new Barcode(Id, code, now);
        _barcodes.Add(barcode);
        Touch(now);
        return DomainResult<Barcode>.Success(barcode);
    }

    public DomainResult RemoveBarcode(BarcodeValue code, DateTimeOffset now)
    {
        Ensure.Utc(now);
        var index = _barcodes.FindIndex(barcode => barcode.Code == code);
        if (index < 0)
        {
            return DomainResult.Failure(CatalogErrors.BarcodeNotFound);
        }

        _barcodes.RemoveAt(index);
        Touch(now);
        return DomainResult.Success();
    }

    /// <summary>
    /// Folds a positive costed posting (<c>INITIAL_STOCK</c>, <c>PURCHASE</c>, restocked <c>RETURN</c>) into the moving
    /// weighted average (U7, <see cref="WeightedAverageCostPolicy"/>). <paramref name="onHandBefore"/> is the balance read
    /// from the row-locked <c>InventoryItem</c> BEFORE its <c>Apply</c>. Returns the old and new values; the caller audits
    /// an actual change as <c>product.cost_changed</c>.
    /// </summary>
    public AverageCostChange FoldIntoAverageCost(Quantity onHandBefore, Quantity quantity, Money unitCost, DateTimeOffset now)
    {
        Ensure.Utc(now);
        var change = new AverageCostChange(AverageCost, WeightedAverageCostPolicy.Fold(AverageCost, onHandBefore, quantity, unitCost));
        if (change.IsChanged)
        {
            AverageCost = change.NewAverageCost;
            Touch(now);
        }

        return change;
    }

    /// <summary>
    /// The audited Owner-only correction (U14, <c>CorrectAverageCostCommand</c>): sets the average directly, rounded to
    /// 4 decimal places away from zero. Writes no stock movement and never touches historical costs. Fails with
    /// <see cref="InventoryErrors.CostUnchanged"/> when the (rounded) value equals the current average.
    /// </summary>
    public DomainResult<AverageCostChange> CorrectAverageCost(decimal newAverageCost, DateTimeOffset now)
    {
        Ensure.Utc(now);
        if (newAverageCost < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(newAverageCost), newAverageCost, "Average cost must not be negative.");
        }

        var rounded = WeightedAverageCostPolicy.Round(newAverageCost);
        if (rounded == AverageCost)
        {
            return DomainResult<AverageCostChange>.Failure(InventoryErrors.CostUnchanged);
        }

        var change = new AverageCostChange(AverageCost, rounded);
        AverageCost = rounded;
        Touch(now);
        return DomainResult<AverageCostChange>.Success(change);
    }

    private void SetName(string name)
    {
        Name = Ensure.Text(name, 1, NameMaxLength);
        SearchName = SearchTextNormalizer.Normalize(Name);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = Ensure.Utc(now);

    private static Money NonNegative(Money value)
        => value.IsNegative ? throw new ArgumentOutOfRangeException(nameof(value), value, "Amount must not be negative.") : value;

    private static Quantity? NonNegative(Quantity? value)
        => value is { IsNegative: true } ? throw new ArgumentOutOfRangeException(nameof(value), value, "Quantity must not be negative.") : value;
}
