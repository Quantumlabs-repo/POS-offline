using System.Globalization;
using System.Windows.Input;
using YourPOS.Presentation.Shell;

namespace YourPOS.Desktop.Services;

/// <summary>
/// The Windows keyboard input language for the Register header chip (DESIGN-SYSTEM §8.3): "EN" / "AR", shown only when
/// more than one input language is installed. Independent of the UI language (§13.11). [Win] verification.
/// </summary>
internal sealed class WindowsInputLanguageMonitor : IInputLanguageMonitor, IDisposable
{
    public WindowsInputLanguageMonitor() => InputLanguageManager.Current.InputLanguageChanged += OnChanged;

    public event EventHandler? Changed;

    public string? CurrentLanguageTag
    {
        get
        {
            var culture = InputLanguageManager.Current.CurrentInputLanguage;
            return culture is null || culture.Equals(CultureInfo.InvariantCulture) ? null : culture.TwoLetterISOLanguageName.ToUpperInvariant();
        }
    }

    public bool HasMultipleLanguages
        => InputLanguageManager.Current.AvailableInputLanguages?.Cast<object>().Count() > 1;

    public void Dispose() => InputLanguageManager.Current.InputLanguageChanged -= OnChanged;

    private void OnChanged(object sender, InputLanguageEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
