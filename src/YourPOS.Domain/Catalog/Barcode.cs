using YourPOS.Domain.Common;

namespace YourPOS.Domain.Catalog;

/// <summary>A barcode assigned to a product (DATABASE §3.1 <c>barcodes</c>); a child of <see cref="Product"/>.</summary>
public sealed class Barcode
{
    private Barcode()
    {
    }

    internal Barcode(Guid productId, BarcodeValue code, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        ProductId = productId;
        Code = code;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid ProductId { get; private set; }

    public BarcodeValue Code { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
