using System.Collections.Frozen;
using System.Text;

namespace YourPOS.Domain.Common;

/// <summary>
/// Stable, language-neutral UPPER_SNAKE codes for domain enums (DATABASE §2.4): <c>StockMovementType.InitialStock</c>
/// ⇄ <c>INITIAL_STOCK</c>, <c>PaymentSource.CashDrawer</c> ⇄ <c>CASH_DRAWER</c>. The persistence value converters and the
/// audit metadata use these codes, so renaming an enum member is a reviewed contract change.
/// </summary>
public static class EnumCode
{
    public static string ToCode<TEnum>(TEnum value)
        where TEnum : struct, Enum
        => Cache<TEnum>.ToCode.TryGetValue(value, out var code)
            ? code
            : throw new ArgumentOutOfRangeException(nameof(value), value, "Undefined enum value.");

    public static TEnum Parse<TEnum>(string code)
        where TEnum : struct, Enum
        => TryParse<TEnum>(code, out var value)
            ? value
            : throw new FormatException($"'{code}' is not a {typeof(TEnum).Name} code.");

    /// <summary>Exact (case-sensitive) match against the UPPER_SNAKE codes.</summary>
    public static bool TryParse<TEnum>(string? code, out TEnum value)
        where TEnum : struct, Enum
    {
        if (code is not null && Cache<TEnum>.FromCode.TryGetValue(code, out value))
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>All codes of <typeparamref name="TEnum"/>, in declaration order (for CHECK constraints and tests).</summary>
    public static IReadOnlyList<string> AllCodes<TEnum>()
        where TEnum : struct, Enum
        => Cache<TEnum>.Codes;

    /// <summary><c>InitialStock</c> → <c>INITIAL_STOCK</c>; <c>Kg</c> → <c>KG</c>; <c>L</c> → <c>L</c>.</summary>
    public static string ToUpperSnake(string pascalCase)
    {
        ArgumentException.ThrowIfNullOrEmpty(pascalCase);
        var builder = new StringBuilder(pascalCase.Length + 4);
        for (var i = 0; i < pascalCase.Length; i++)
        {
            var current = pascalCase[i];
            if (i > 0 && char.IsUpper(current))
            {
                var previous = pascalCase[i - 1];
                var nextIsLower = i + 1 < pascalCase.Length && char.IsLower(pascalCase[i + 1]);
                if (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower))
                {
                    builder.Append('_');
                }
            }

            builder.Append(char.ToUpperInvariant(current));
        }

        return builder.ToString();
    }

    private static class Cache<TEnum>
        where TEnum : struct, Enum
    {
        public static readonly IReadOnlyList<string> Codes =
            [.. Enum.GetValues<TEnum>().Select(value => ToUpperSnake(value.ToString()))];

        public static readonly FrozenDictionary<TEnum, string> ToCode =
            Enum.GetValues<TEnum>().ToFrozenDictionary(value => value, value => ToUpperSnake(value.ToString()));

        public static readonly FrozenDictionary<string, TEnum> FromCode =
            Enum.GetValues<TEnum>().ToFrozenDictionary(value => ToUpperSnake(value.ToString()), value => value, StringComparer.Ordinal);
    }
}
