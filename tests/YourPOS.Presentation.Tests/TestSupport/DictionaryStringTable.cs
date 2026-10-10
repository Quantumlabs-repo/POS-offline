using System.Globalization;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.TestSupport;

/// <summary>
/// In-memory <see cref="IStringTable"/>: one dictionary per two-letter language, with the ResourceManager-like fallback
/// to the neutral (English) table when the language has no entry.
/// </summary>
internal sealed class DictionaryStringTable : IStringTable
{
    private readonly Dictionary<string, Dictionary<string, string>> _tables = new(StringComparer.Ordinal)
    {
        ["en"] = new(StringComparer.Ordinal),
        ["ar"] = new(StringComparer.Ordinal),
    };

    public List<(string Key, string Culture)> Lookups { get; } = [];

    public DictionaryStringTable Add(string key, string english, string? arabic = null)
    {
        _tables["en"][key] = english;
        if (arabic is not null)
        {
            _tables["ar"][key] = arabic;
        }

        return this;
    }

    public string? Find(string key, CultureInfo culture)
    {
        Lookups.Add((key, culture.Name));
        if (_tables.TryGetValue(culture.TwoLetterISOLanguageName, out var table) && table.TryGetValue(key, out var value))
        {
            return value;
        }

        return _tables["en"].GetValueOrDefault(key);
    }
}
