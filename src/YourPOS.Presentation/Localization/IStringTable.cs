using System.Globalization;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// The resource port of <see cref="LocalizationService"/> (P3-D1). Desktop implements it over the
/// <c>Strings.resx</c> / <c>Strings.ar.resx</c> ResourceManager (<c>ResxStringTable</c>); tests use a dictionary.
/// </summary>
public interface IStringTable
{
    /// <summary>
    /// The string for <paramref name="key"/> in <paramref name="culture"/> (with the usual neutral-language fallback),
    /// or <see langword="null"/> when the key does not exist. Never throws for a missing key or resource set.
    /// </summary>
    string? Find(string key, CultureInfo culture);
}
