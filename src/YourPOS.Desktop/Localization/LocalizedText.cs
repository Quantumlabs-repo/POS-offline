namespace YourPOS.Desktop.Localization;

/// <summary>
/// Text a ViewModel wants on screen, held as a resource key plus named arguments (ARCHITECTURE §11.6) instead of a
/// finished string, so it re-renders in the new language after a runtime switch. Render it in XAML with
/// <c>{loc:TrBinding PropertyName}</c> (or <see cref="LocalizedTextConverter"/>).
/// </summary>
public sealed record LocalizedText(string Key, IReadOnlyDictionary<string, object>? Args = null)
{
    public static LocalizedText Of(string key) => new(key);

    /// <summary>The display text of an enum value: key <c>Enum.{Type}.{Value}</c> (DESIGN-SYSTEM §13.10).</summary>
    public static LocalizedText ForEnum<TEnum>(TEnum value)
        where TEnum : struct, Enum => new(EnumKey(value));

    public static string EnumKey(Enum value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return $"Enum.{value.GetType().Name}.{value}";
    }
}
