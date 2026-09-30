using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Microsoft.Extensions.Logging;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// <see cref="ILocalizationService"/> over <c>Resources/Strings.resx</c> (neutral English) and <c>Strings.ar.resx</c>
/// (satellite assembly), read through a <see cref="ResourceManager"/> with an explicit culture so lookups never depend
/// on the calling thread's culture.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private const string ResourceBaseName = "YourPOS.Desktop.Resources.Strings";

    private static readonly ResourceManager _resources =
        new(ResourceBaseName, typeof(LocalizationService).Assembly);

    private readonly ILogger<LocalizationService> _logger;
    private readonly ConcurrentDictionary<string, byte> _reportedMissing = new(StringComparer.Ordinal);

    private CultureInfo _uiCulture;

    public LocalizationService(ILogger<LocalizationService> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        CurrentLanguage = SupportedLanguages.English;
        _uiCulture = CultureInfo.GetCultureInfo(CurrentLanguage);
        FormattingCulture = FormattingCultureFactory.Create(CurrentLanguage);
        XmlLanguage = XmlLanguage.GetLanguage(CurrentLanguage);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    public string CurrentLanguage { get; private set; }

    public FlowDirection FlowDirection { get; private set; } = FlowDirection.LeftToRight;

    public XmlLanguage XmlLanguage { get; private set; }

    public CultureInfo FormattingCulture { get; private set; }

    public string this[string key] => Lookup(key);

    public string Format(string key, params object?[] args)
        => Fill(key, Lookup(key), named: null, positional: args);

    public string Format(LocalizedText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Fill(text.Key, Lookup(text.Key), text.Args, positional: null);
    }

    public void SetLanguage(string language)
    {
        var code = SupportedLanguages.Normalize(language)
            ?? throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported UI language.");

        var uiCulture = CultureInfo.GetCultureInfo(code);
        CultureInfo.CurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;

        if (code == CurrentLanguage)
        {
            return;
        }

        _uiCulture = uiCulture;
        CurrentLanguage = code;
        FlowDirection = SupportedLanguages.IsRightToLeft(code) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        XmlLanguage = XmlLanguage.GetLanguage(code);
        FormattingCulture = FormattingCultureFactory.Create(code);

        _logger.LogInformation("UI language changed to {Language}", code);

        OnPropertyChanged(nameof(CurrentLanguage));
        OnPropertyChanged(nameof(FlowDirection));
        OnPropertyChanged(nameof(XmlLanguage));
        OnPropertyChanged(nameof(FormattingCulture));
        OnPropertyChanged(Binding.IndexerName);
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private string Lookup(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return "[?]";
        }

        string? value;
        try
        {
            value = _resources.GetString(key, _uiCulture);
        }
        catch (MissingManifestResourceException ex)
        {
            ReportMissing(key, ex);
            return Marker(key);
        }

        if (string.IsNullOrEmpty(value))
        {
            ReportMissing(key, null);
            return Marker(key);
        }

        return value;
    }

    private string Fill(
        string key, string template, IReadOnlyDictionary<string, object>? named, IReadOnlyList<object?>? positional)
        => TemplateFormatter.Format(
            template,
            named,
            positional,
            FormattingCulture,
            isolateLtrRuns: FlowDirection == FlowDirection.RightToLeft,
            Lookup,
            placeholder => _logger.LogWarning(
                "Localization placeholder {Placeholder} of key {Key} has no argument", placeholder, key));

    private void ReportMissing(string key, Exception? exception)
    {
        if (_reportedMissing.TryAdd(key, 0))
        {
            _logger.LogWarning(exception, "Missing localization key {Key} for language {Language}", key, CurrentLanguage);
        }
    }

    private static string Marker(string key) => "[" + key + "]";

    private void OnPropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
