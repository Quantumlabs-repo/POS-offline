using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Desktop.Localization;

namespace YourPOS.Desktop.Shell;

/// <summary>
/// Phase 1 placeholder shell: proves DI, localization and the runtime EN/AR + LTR/RTL switch. Phase 3 replaces it with
/// the real shell (navigation rail, status bar, content region; ARCHITECTURE §11.1).
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;

    public ShellViewModel(ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        _localization = localization;
    }

    /// <summary>Example of ViewModel-held text: a key, rendered by <c>{loc:TrBinding Status}</c>.</summary>
    [ObservableProperty]
    private LocalizedText _status = LocalizedText.Of("Shell.Status.Ready");

    [RelayCommand]
    private void ToggleLanguage()
        => _localization.SetLanguage(
            _localization.CurrentLanguage == SupportedLanguages.Arabic ? SupportedLanguages.English : SupportedLanguages.Arabic);
}
