using YourPOS.Domain.Identity;

namespace YourPOS.Domain.Common;

/// <summary>
/// Login identifier (ARCHITECTURE §4.2, SECURITY §5.3): trimmed, <see cref="MinLength"/>–<see cref="MaxLength"/>
/// characters, no control characters. Stored as entered; equality and hashing are case-insensitive (the database
/// enforces uniqueness on <c>lower(username)</c>).
/// </summary>
public readonly record struct Username
{
    public const int MinLength = 3;
    public const int MaxLength = 32;

    private Username(string value) => Value = value;

    public string Value { get; }

    public static DomainResult<Username> Create(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: >= MinLength and <= MaxLength } && !trimmed.Any(char.IsControl)
            ? DomainResult<Username>.Success(new Username(trimmed))
            : DomainResult<Username>.Failure(IdentityErrors.InvalidUsername);
    }

    /// <summary>Rehydrates a stored or trusted value; throws <see cref="FormatException"/> when it is not a valid username.</summary>
    public static Username Parse(string value)
    {
        var result = Create(value);
        return result.IsSuccess ? result.Value : throw new FormatException("Invalid username.");
    }

    public bool Equals(Username other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => Value is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value ?? string.Empty;
}
