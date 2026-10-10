using System.ComponentModel;

namespace YourPOS.Presentation.Formatting;

/// <summary>
/// The non-sensitive store display settings the UI needs before and after sign-in (P3-D4): store name, money format
/// and the store's default UI language. Raises <see cref="INotifyPropertyChanged.PropertyChanged"/> when the settings
/// are (re)loaded, so formatted values re-render. Implemented by the shell/startup work package from
/// <c>GetDisplaySettingsQuery</c>.
/// </summary>
public interface IDisplaySettings : INotifyPropertyChanged
{
    /// <summary>The store's business name (user data, any script).</summary>
    string StoreName { get; }

    /// <summary>The store's money format; <see cref="CurrencyFormat.Neutral"/> until loaded.</summary>
    CurrencyFormat Currency { get; }

    /// <summary>The store default UI language (<c>en</c> | <c>ar</c>), used before sign-in and for users without a preference.</summary>
    string DefaultUiLanguage { get; }
}
