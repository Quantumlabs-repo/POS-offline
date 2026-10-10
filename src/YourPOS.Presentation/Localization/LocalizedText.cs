namespace YourPOS.Presentation.Localization;

/// <summary>
/// Text a ViewModel wants on screen, held as a resource key plus named arguments (ARCHITECTURE §11.6) instead of a
/// finished string, so it re-renders in the new language after a runtime switch. Render it in XAML with
/// <c>{loc:TrBinding PropertyName}</c>, or in code with <see cref="ILocalizationService.Format(LocalizedText)"/>.
/// </summary>
/// <remarks>
/// A plural message (<see cref="Plural"/>) keeps the base key and <see cref="PluralCount"/>; the service selects
/// <c>{Key}.{category}</c> (DESIGN-SYSTEM §13.10) for the language current at render time, so a language switch
/// re-selects the category (Arabic has six, English two).
/// </remarks>
public sealed record LocalizedText(string Key, IReadOnlyDictionary<string, object>? Args = null)
{
    /// <summary>The placeholder name under which <see cref="Plural"/> exposes the count.</summary>
    public const string CountArgument = "count";

    /// <summary>The count that selects the plural category, or <see langword="null"/> for a plain key.</summary>
    public decimal? PluralCount { get; init; }

    public static LocalizedText Of(string key) => new(key);

    /// <summary>
    /// A plural family: resolves to <c>{baseKey}.{zero|one|two|few|many|other}</c> per <see cref="PluralRules"/>.
    /// <paramref name="count"/> is also the <c>{count}</c> placeholder unless <paramref name="args"/> supplies one.
    /// </summary>
    public static LocalizedText Plural(string baseKey, decimal count, IReadOnlyDictionary<string, object>? args = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseKey);
        var merged = new Dictionary<string, object>(StringComparer.Ordinal);
        if (args is not null)
        {
            foreach (var (name, value) in args)
            {
                merged[name] = value;
            }
        }

        merged.TryAdd(CountArgument, count);
        return new LocalizedText(baseKey, merged) { PluralCount = count };
    }

    /// <summary>The display text of an enum value: key <c>Enum.{Type}.{Value}</c> (DESIGN-SYSTEM §13.10).</summary>
    public static LocalizedText ForEnum<TEnum>(TEnum value)
        where TEnum : struct, Enum => new(EnumKey(value));

    public static string EnumKey(Enum value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return $"Enum.{value.GetType().Name}.{value}";
    }
}
