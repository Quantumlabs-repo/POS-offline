using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// Runtime UI localization (ARCHITECTURE §11.6). A singleton: XAML binds to the indexer through <c>{loc:Tr Key}</c>, so
/// raising <c>Item[]</c> re-renders every label in place when the language changes (no restart, no view reload).
/// </summary>
public interface ILocalizationService : INotifyPropertyChanged
{
    /// <summary>The localized string for <paramref name="key"/>, or a visible <c>[Key]</c> marker when it is missing.</summary>
    string this[string key] { get; }

    /// <summary>The current UI language: <c>en</c> or <c>ar</c> (<see cref="SupportedLanguages"/>).</summary>
    string CurrentLanguage { get; }

    /// <summary><see cref="FlowDirection.RightToLeft"/> for Arabic, otherwise <see cref="FlowDirection.LeftToRight"/>.</summary>
    FlowDirection FlowDirection { get; }

    /// <summary>The <c>xml:lang</c> for window roots (drives WPF font fallback and hyphenation, not number formatting).</summary>
    XmlLanguage XmlLanguage { get; }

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

    /// <summary>Formats a <see cref="LocalizedText"/> (key plus named arguments) in the current language.</summary>
    string Format(LocalizedText text);

    /// <summary>
    /// Switches the UI language at runtime: sets <see cref="CultureInfo.CurrentUICulture"/> and the default thread UI
    /// culture, updates <see cref="FlowDirection"/>, and raises the change notifications.
    /// </summary>
    void SetLanguage(string language);
}
