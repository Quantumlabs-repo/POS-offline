using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Desktop.Localization;

namespace YourPOS.Desktop.Shell;

/// <summary>
/// Phase 1 placeholder shell: proves DI, localization and the runtime EN/AR + LTR/RTL switch, and shows the optional
/// hardware warnings (U15). Phase 3 replaces it with the real shell (navigation rail, status bar, content region;
/// ARCHITECTURE §11.1), where the hardware warnings move to the status bar.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly ILocalizationService _localization;
    private readonly IHardwareProfile _hardware;
    private readonly SynchronizationContext? _uiContext;

    public ShellViewModel(ILocalizationService localization, IHardwareProfile hardware)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(hardware);
        _localization = localization;
        _hardware = hardware;
        _uiContext = SynchronizationContext.Current;
        _hardware.Changed += OnHardwareChanged;
        RefreshHardwareNotices();
    }

    /// <summary>Example of ViewModel-held text: a key, rendered by <c>{loc:TrBinding Status}</c>.</summary>
    [ObservableProperty]
    private LocalizedText _status = LocalizedText.Of("Shell.Status.Ready");

    /// <summary>One entry per enabled device that is not usable; empty when every device is Ready or Disabled.</summary>
    public ObservableCollection<LocalizedText> HardwareNotices { get; } = [];

    public void Dispose() => _hardware.Changed -= OnHardwareChanged;

    [RelayCommand]
    private void ToggleLanguage()
        => _localization.SetLanguage(
            _localization.CurrentLanguage == SupportedLanguages.Arabic ? SupportedLanguages.English : SupportedLanguages.Arabic);

    // The profile raises Changed on the configuration file-watcher thread.
    private void OnHardwareChanged(object? sender, EventArgs e)
    {
        if (_uiContext is null)
        {
            RefreshHardwareNotices();
        }
        else
        {
            _uiContext.Post(_ => RefreshHardwareNotices(), null);
        }
    }

    private void RefreshHardwareNotices()
    {
        HardwareNotices.Clear();
        foreach (var notice in Shell.HardwareNotices.For(_hardware))
        {
            HardwareNotices.Add(notice);
        }
    }
}
