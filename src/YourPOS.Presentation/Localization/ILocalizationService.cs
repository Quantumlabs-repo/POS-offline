using System.ComponentModel;
using System.Globalization;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// Runtime UI localization (ARCHITECTURE §11.6), WPF-free (P3-D1). A singleton: XAML binds to the indexer through
/// <c>{loc:Tr Key}</c>, so raising <c>Item[]</c> re-renders every label in place when the language changes (no restart,
/// no view reload). Desktop maps <see cref="IsRightToLeft"/> to <c>FlowDirection</c> and <see cref="CurrentLanguage"/>
/// to <c>xml:lang</c> with converters on the window root (<c>LocalizationRoot</c>).
/// </summary>
public interface ILocalizationService : INotifyPropertyChanged
{
    /// <summary>The localized string for <paramref name="key"/>, or a visible <c>[Key]</c> marker when it is missing.</summary>
    string this[string key] { get; }

    /// <summary>
    /// The current UI language: <c>en</c> or <c>ar</c> (<see cref="SupportedLanguages"/>), or a pseudo-locale in Debug
    /// review builds.
    /// </summary>
    string CurrentLanguage { get; }

    /// <summary><see langword="true"/> for Arabic (and the mirrored pseudo-locale): the UI flows right to left.</summary>
    bool IsRightToLeft { get; }

    /// <summary>
    /// The app-built formatting culture for the current language (<see cref="FormattingCultureFactory"/>): Western digits,
    /// explicit Gregorian calendar, localized month/day names. Never the Windows regional culture.
    /// </summary>
    CultureInfo FormattingCulture { get; }

    /// <summary>Raised after <see cref="SetLanguage"/> changed the language.</summary>
    event EventHandler? LanguageChanged;

    /// <summary>
    /// Formats a resource template. Placeholders are named (<c>{product}</c>, resolved from a dictionary argument) or
    /// positional (<c>{0}</c>). See <see cref="TemplateFormatter"/>.
    /// </summary>
    string Format(string key, params object?[] args);

    /// <summary>
    /// Formats a <see cref="LocalizedText"/> (key plus named arguments) in the current language; a plural text selects
    /// its category key here (<see cref="LocalizedText.Plural"/>).
    /// </summary>
    string Format(LocalizedText text);

    /// <summary>
    /// Display text for a bound value: <see cref="LocalizedText"/> → <see cref="Format(LocalizedText)"/>;
    /// <c>Error</c> → its message (<c>ErrorText.ToText</c>); an enum → <c>Enum.{Type}.{Value}</c>; a string passes
    /// through unchanged (already user data, e.g. a product name); <see langword="null"/> → empty; anything else →
    /// invariant <c>ToString</c>.
    /// </summary>
    string Render(object? value);

    /// <summary>
    /// Switches the UI language at runtime: sets <see cref="CultureInfo.CurrentUICulture"/> and the default thread UI
    /// culture, updates <see cref="IsRightToLeft"/>, and raises the change notifications. Throws
    /// <see cref="ArgumentOutOfRangeException"/> for an unsupported language.
    /// </summary>
    void SetLanguage(string language);
}
