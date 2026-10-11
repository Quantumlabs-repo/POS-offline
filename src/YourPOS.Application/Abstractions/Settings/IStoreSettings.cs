using YourPOS.Domain.Common;

namespace YourPOS.Application.Abstractions.Settings;

/// <summary>
/// Typed read access to the business settings sections of <c>application_settings</c> (ARCHITECTURE §3.11, DATABASE.md
/// §11). Phase 5 needs the inventory and tax sections; later phases add StoreProfile, Currency and Receipt accessors.
/// A missing or unreadable section falls back to the documented defaults and is logged (never a silent unsafe default:
/// the defaults are the seeded values).
/// </summary>
public interface IStoreSettings
{
    Task<InventoryDefaults> GetInventoryDefaultsAsync(CancellationToken ct);

    Task<TaxDefaults> GetTaxDefaultsAsync(CancellationToken ct);
}

/// <summary>The <c>inventory</c> section: <c>allowNegativeStock</c> (D3, SALE only) and <c>defaultMinStock</c> (D11).</summary>
public sealed record InventoryDefaults(bool AllowNegativeStock, Quantity DefaultMinStock)
{
    public static readonly InventoryDefaults Seeded = new(true, new Quantity(5m));
}

/// <summary>The <c>tax</c> section as far as products need it: the default rate prefilled on product creation.</summary>
public sealed record TaxDefaults(bool Enabled, bool PricesIncludeTax, Percentage DefaultRate)
{
    public static readonly TaxDefaults Seeded = new(false, true, Percentage.Zero);
}
