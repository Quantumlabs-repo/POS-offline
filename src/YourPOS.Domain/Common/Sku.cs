using YourPOS.Domain.Catalog;

namespace YourPOS.Domain.Common;

/// <summary>
/// Optional internal product code (ARCHITECTURE §4.2): trimmed, upper-cased, 1–<see cref="MaxLength"/> characters of
/// <c>[A-Z0-9-_.]</c>. Uniqueness (case-insensitive, all products) is a database/handler rule.
/// </summary>
public readonly record struct Sku
{
    public const int MaxLength = 64;

    private Sku(string value) => Value = value;

    public string Value { get; }

    public static DomainResult<Sku> Create(string? value)
    {
        var normalized = value?.Trim().ToUpperInvariant();
        return normalized is { Length: > 0 and <= MaxLength } && normalized.All(IsAllowed)
            ? DomainResult<Sku>.Success(new Sku(normalized))
            : DomainResult<Sku>.Failure(CatalogErrors.InvalidSku);
    }

    /// <summary>Rehydrates a stored or trusted value; throws <see cref="FormatException"/> when it is not a valid SKU.</summary>
    public static Sku Parse(string value)
    {
        var result = Create(value);
        return result.IsSuccess ? result.Value : throw new FormatException("Invalid SKU.");
    }

    public override string ToString() => Value ?? string.Empty;

    private static bool IsAllowed(char c) => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_' or '.';
}
