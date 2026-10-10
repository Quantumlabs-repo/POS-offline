using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Common;
using YourPOS.Presentation.Errors;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// <see cref="ILocalizationService"/> over an <see cref="IStringTable"/> (P3-D1). Every lookup passes an explicit
/// culture, so results never depend on the calling thread's culture. A missing key renders as a visible <c>[Key]</c>
/// marker and is logged once per key.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    /// <summary>The indexer's change-notification name (WPF's <c>Binding.IndexerName</c>).</summary>
    public const string IndexerPropertyName = "Item[]";

    private readonly IStringTable _strings;
    private readonly ILogger<LocalizationService> _logger;
    private readonly bool _allowPseudoLocales;
    private readonly ConcurrentDictionary<string, byte> _reportedMissing = new(StringComparer.Ordinal);

    private CultureInfo _uiCulture;
    private bool _pseudo;

    /// <param name="strings">The resource port.</param>
    /// <param name="logger">Logs missing keys and placeholders.</param>
    /// <param name="allowPseudoLocales">
    /// Accept <see cref="SupportedLanguages.PseudoLocales"/> in <see cref="SetLanguage"/>. Only Debug builds pass
    /// <see langword="true"/> (DESIGN-SYSTEM §13.12: pseudo-locales never ship in Release).
    /// </param>
    public LocalizationService(IStringTable strings, ILogger<LocalizationService> logger, bool allowPseudoLocales = false)
    {
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(logger);
        _strings = strings;
        _logger = logger;
        _allowPseudoLocales = allowPseudoLocales;
        CurrentLanguage = SupportedLanguages.English;
        _uiCulture = CultureInfo.GetCultureInfo(CurrentLanguage);
        FormattingCulture = FormattingCultureFactory.Create(CurrentLanguage);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    public string CurrentLanguage { get; private set; }

    public bool IsRightToLeft { get; private set; }

    public CultureInfo FormattingCulture { get; private set; }

    public string this[string key] => Lookup(key);

    public string Format(string key, params object?[] args)
        => Fill(key, Lookup(key), named: null, positional: args);

    public string Format(LocalizedText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = text.PluralCount is { } count ? PluralKey(text.Key, count) : text.Key;
        return Fill(key, Lookup(key), text.Args, positional: null);
    }

    public string Render(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        LocalizedText text => Format(text),
        Error error => Format(ErrorText.ToText(error)),
        Enum enumValue => Lookup(LocalizedText.EnumKey(enumValue)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    public void SetLanguage(string language)
    {
        var code = SupportedLanguages.Normalize(language)
            ?? (_allowPseudoLocales ? SupportedLanguages.NormalizePseudoLocale(language) : null)
            ?? throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported UI language.");

        var baseLanguage = SupportedLanguages.BaseLanguageOf(code);
        var uiCulture = CultureInfo.GetCultureInfo(baseLanguage);
        CultureInfo.CurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;

        if (code == CurrentLanguage)
        {
            return;
        }

        var wasRightToLeft = IsRightToLeft;
        _uiCulture = uiCulture;
        _pseudo = SupportedLanguages.IsPseudoLocale(code);
        CurrentLanguage = code;
        IsRightToLeft = SupportedLanguages.IsRightToLeft(code);
        FormattingCulture = FormattingCultureFactory.Create(baseLanguage);

        _logger.LogInformation("UI language changed to {Language}", code);

        OnPropertyChanged(nameof(CurrentLanguage));
        if (wasRightToLeft != IsRightToLeft)
        {
            OnPropertyChanged(nameof(IsRightToLeft));
        }

        OnPropertyChanged(nameof(FormattingCulture));
        OnPropertyChanged(IndexerPropertyName);
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// <c>{baseKey}.{category}</c> for the current language. A family missing the selected category falls back to
    /// <c>{baseKey}.other</c> (the missing key is still logged once, so the parity gap is visible in the log).
    /// </summary>
    private string PluralKey(string baseKey, decimal count)
    {
        var category = PluralRules.Select(CurrentLanguage, count);
        var key = baseKey + "." + PluralRules.KeySuffix(category);
        if (category == PluralCategory.Other || Find(key) is not null)
        {
            return key;
        }

        ReportMissing(key);
        return baseKey + "." + PluralRules.KeySuffix(PluralCategory.Other);
    }

    private string? Find(string key)
    {
        var value = _strings.Find(key, _uiCulture);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private string Lookup(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return "[?]";
        }

        var value = Find(key);
        if (value is null)
        {
            ReportMissing(key);
            return Marker(key);
        }

        return _pseudo ? PseudoLocalizer.Transform(value) : value;
    }

    private string Fill(
        string key, string template, IReadOnlyDictionary<string, object>? named, IReadOnlyList<object?>? positional)
        => TemplateFormatter.Format(
            template,
            named,
            positional,
            FormattingCulture,
            isolateLtrRuns: IsRightToLeft,
            Lookup,
            placeholder => _logger.LogWarning(
                "Localization placeholder {Placeholder} of key {Key} has no argument", placeholder, key),
            Format);

    private void ReportMissing(string key)
    {
        if (_reportedMissing.TryAdd(key, 0))
        {
            _logger.LogWarning("Missing localization key {Key} for language {Language}", key, CurrentLanguage);
        }
    }

    private static string Marker(string key) => "[" + key + "]";

    private void OnPropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
