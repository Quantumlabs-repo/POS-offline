using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Domain.Catalog;

namespace YourPOS.Application.Catalog;

// Catalog product commands (ARCHITECTURE §3.1, LICENSING.md §6.2: products.manage, Blocked in Restricted/Invalid).
// Every product edit takes the D2 step-3 inventory row lock of the product BEFORE loading it (ARCHITECTURE §8, review B6),
// so a concurrent costed posting is never failed by an xmin conflict from a mere edit.

/// <summary>
/// Creates a product and its zero-stock <c>InventoryItem</c> in one transaction (ARCHITECTURE §3.1). Opening stock is
/// posted afterwards with <c>AdjustStockCommand</c> (<c>InitialStock</c>, unit cost required, U7). The average cost starts
/// at 0 and is never set here. <paramref name="TaxRatePercent"/> null → the store default (<c>tax.defaultRatePercent</c>);
/// <paramref name="MinStock"/> null → the store default applies at read time (D11).
/// Audit <c>product.created</c>. Returns the new product id.
/// </summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record CreateProductCommand(
    string Name,
    string? Sku,
    Guid? CategoryId,
    SaleUnit SaleUnit,
    decimal SalePrice,
    decimal? TaxRatePercent,
    decimal? MinStock,
    IReadOnlyList<string>? Barcodes) : ICommand<Guid>;

/// <summary>
/// Edits the descriptive fields of a product (name, SKU, category, sale unit, tax rate, minimum stock). Never changes the
/// price (<see cref="ChangeProductPriceCommand"/>), the activation (<see cref="SetProductActiveCommand"/>), barcodes, or
/// the average cost (<c>CorrectAverageCostCommand</c>). Changing the sale unit to <c>EACH</c> is allowed only while the
/// stock on hand is a whole number. Audit <c>product.updated</c> with the changed fields (old/new); no row when nothing changed.
/// </summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record UpdateProductCommand(
    Guid ProductId,
    string Name,
    string? Sku,
    Guid? CategoryId,
    SaleUnit SaleUnit,
    decimal TaxRatePercent,
    decimal? MinStock) : ICommand<Unit>;

/// <summary>Changes the selling price. Audit <c>product.price_changed</c> {productId, oldPrice, newPrice}; same price → no-op.</summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record ChangeProductPriceCommand(Guid ProductId, decimal NewSalePrice) : ICommand<Unit>;

/// <summary>
/// Activates or deactivates a product (never deleted; a deactivated product cannot be sold or purchased, history stays).
/// Audit <c>product.activated</c> / <c>product.deactivated</c>; already in that state → no-op.
/// </summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record SetProductActiveCommand(Guid ProductId, bool IsActive) : ICommand<Unit>;

/// <summary>
/// Adds a barcode (normalized <c>BarcodeValue</c>: trimmed, printable ASCII, 1–64). Store-wide unique: the handler
/// checks first (<c>Catalog.DuplicateBarcode</c>), <c>ux_barcodes_code</c> is the backstop. Audit <c>product.barcode_added</c>.
/// </summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record AddBarcodeCommand(Guid ProductId, string Code) : ICommand<Unit>;

/// <summary>Removes a barcode from the product (<c>Catalog.BarcodeNotFound</c> if it does not carry it). Audit <c>product.barcode_removed</c>.</summary>
[RequiresPermission(PermissionCodes.ProductsManage)]
[Transactional]
public sealed record RemoveBarcodeCommand(Guid ProductId, string Code) : ICommand<Unit>;
