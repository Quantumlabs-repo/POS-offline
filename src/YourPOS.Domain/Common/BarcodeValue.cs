using YourPOS.Domain.Catalog;

namespace YourPOS.Domain.Common;

/// <summary>
/// A barcode exactly as scanned, trimmed (ARCHITECTURE §4.2, DATABASE §3.1): 1–<see cref="MaxLength"/> printable
/// ASCII characters (U+0021–U+007E), no whitespace. No check-digit enforcement. Store-wide uniqueness is a
/// database/handler rule.
/// </summary>
public readonly record struct BarcodeValue
{
    public const int MaxLength = 64;

    private BarcodeValue(string value) => Value = value;

    public string Value { get; }

    public static DomainResult<BarcodeValue> Create(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 and <= MaxLength } && trimmed.All(c => c is >= '!' and <= '~')
            ? DomainResult<BarcodeValue>.Success(new BarcodeValue(trimmed))
            : DomainResult<BarcodeValue>.Failure(CatalogErrors.InvalidBarcode);
    }

    /// <summary>Rehydrates a stored or trusted value; throws <see cref="FormatException"/> when it is not a valid barcode.</summary>
    public static BarcodeValue Parse(string value)
    {
        var result = Create(value);
        return result.IsSuccess ? result.Value : throw new FormatException("Invalid barcode.");
    }

    public override string ToString() => Value ?? string.Empty;
}
