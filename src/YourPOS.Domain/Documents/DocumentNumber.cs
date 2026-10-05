using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace YourPOS.Domain.Documents;

/// <summary>
/// A gapless document number with its kind (ARCHITECTURE §4.1–4.2, DATABASE §6): displayed as <c>S-000123</c>,
/// <c>R-000009</c> or <c>P-000045</c>, always with Western digits and at least <see cref="MinDigits"/> digits.
/// </summary>
public readonly record struct DocumentNumber
{
    public const int MinDigits = 6;

    public DocumentNumber(DocumentKind kind, long value)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undefined document kind.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        Kind = kind;
        Value = value;
    }

    public DocumentKind Kind { get; }

    public long Value { get; }

    /// <summary>The display prefix seeded in <c>document_counters.prefix</c>.</summary>
    public static char PrefixOf(DocumentKind kind) => kind switch
    {
        DocumentKind.Sale => 'S',
        DocumentKind.Return => 'R',
        DocumentKind.Purchase => 'P',
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Undefined document kind."),
    };

    public string Format()
        => PrefixOf(Kind) + "-" + Value.ToString("D" + MinDigits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public override string ToString() => Format();

    /// <summary>
    /// Parses <c>S-000123</c> (also <c>s-123</c>): a known prefix (any case), a hyphen, then 1–18 ASCII digits whose
    /// value is positive. Surrounding whitespace is ignored. Arabic-Indic digits are not accepted.
    /// </summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out DocumentNumber number)
    {
        number = default;
        var trimmed = text?.Trim();
        if (trimmed is null || trimmed.Length < 3 || trimmed[1] != '-')
        {
            return false;
        }

        DocumentKind? kind = char.ToUpperInvariant(trimmed[0]) switch
        {
            'S' => DocumentKind.Sale,
            'R' => DocumentKind.Return,
            'P' => DocumentKind.Purchase,
            _ => null,
        };

        var digits = trimmed.AsSpan(2);
        if (kind is null || digits.Length > 18 || digits.ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        var value = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        if (value <= 0)
        {
            return false;
        }

        number = new DocumentNumber(kind.Value, value);
        return true;
    }
}
