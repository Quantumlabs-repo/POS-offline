using System.Runtime.CompilerServices;

namespace YourPOS.Domain.Common;

/// <summary>
/// Argument guards for programming errors (wrong ids, non-UTC instants, out-of-contract values). Expected business
/// failures return <see cref="DomainResult"/> instead.
/// </summary>
internal static class Ensure
{
    public static Guid NotEmpty(Guid value, [CallerArgumentExpression(nameof(value))] string? name = null)
        => value == Guid.Empty ? throw new ArgumentException("Identifier must not be empty.", name) : value;

    public static Guid? NotEmpty(Guid? value, [CallerArgumentExpression(nameof(value))] string? name = null)
        => value == Guid.Empty ? throw new ArgumentException("Identifier must not be empty.", name) : value;

    /// <summary>Domain instants are UTC: the caller passes <c>IClock.UtcNow</c> (DATABASE §2.3).</summary>
    public static DateTimeOffset Utc(DateTimeOffset value, [CallerArgumentExpression(nameof(value))] string? name = null)
        => value.Offset != TimeSpan.Zero
            ? throw new ArgumentException("Timestamps must be UTC (zero offset).", name)
            : value;

    public static long Positive(long value, [CallerArgumentExpression(nameof(value))] string? name = null)
        => value <= 0 ? throw new ArgumentOutOfRangeException(name, value, "Value must be positive.") : value;

    public static TEnum Defined<TEnum>(TEnum value, [CallerArgumentExpression(nameof(value))] string? name = null)
        where TEnum : struct, Enum
        => Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "Undefined enum value.");

    /// <summary>Trimmed text of <paramref name="minLength"/>..<paramref name="maxLength"/> characters.</summary>
    public static string Text(string? value, int minLength, int maxLength, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(value, name);
        var trimmed = value.Trim();
        return trimmed.Length < minLength || trimmed.Length > maxLength
            ? throw new ArgumentException($"Text must be {minLength}-{maxLength} characters after trimming.", name)
            : trimmed;
    }

    /// <summary>Optional trimmed text: null or blank becomes null; otherwise at most <paramref name="maxLength"/> characters.</summary>
    public static string? OptionalText(string? value, int maxLength, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        var trimmed = TextRules.NullIfBlank(value);
        return trimmed is not null && trimmed.Length > maxLength
            ? throw new ArgumentException($"Text must be at most {maxLength} characters.", name)
            : trimmed;
    }
}
