namespace YourPOS.Infrastructure.Errors;

/// <summary>
/// Maps known PostgreSQL unique-constraint names to specific error codes (ARCHITECTURE §13.2, for example
/// <c>ux_barcodes_code</c> → <c>Barcode.Duplicate</c>). Empty in Phase 1; feature phases register their constraints.
/// Every mapped code needs an <c>Error.{Code}</c> resource key in both languages.
/// </summary>
public sealed class UniqueConstraintErrorMap
{
    private readonly Dictionary<string, string> _codes;

    public UniqueConstraintErrorMap()
        : this([])
    {
    }

    public UniqueConstraintErrorMap(IEnumerable<KeyValuePair<string, string>> constraintCodes)
    {
        ArgumentNullException.ThrowIfNull(constraintCodes);
        _codes = new Dictionary<string, string>(constraintCodes, StringComparer.Ordinal);
    }

    public bool TryGetCode(string? constraintName, out string code)
    {
        if (constraintName is not null && _codes.TryGetValue(constraintName, out var mapped))
        {
            code = mapped;
            return true;
        }

        code = string.Empty;
        return false;
    }
}
