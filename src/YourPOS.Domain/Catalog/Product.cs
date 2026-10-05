using YourPOS.Domain.Common;
using YourPOS.Domain.Search;

namespace YourPOS.Domain.Catalog;

/// <summary>
/// A sellable product (DATABASE §3.1 <c>products</c>, ARCHITECTURE §3.1). Owns its <see cref="Barcode"/> children.
/// <see cref="SearchName"/> always equals <see cref="SearchTextNormalizer.Normalize"/> of <see cref="Name"/>.
/// <see cref="AverageCost"/> is the system-maintained moving weighted-average cost (U7): it starts at zero and no
/// method here sets it (costed postings and the Owner-only correction add their behaviors in Phase 5).
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 200;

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
