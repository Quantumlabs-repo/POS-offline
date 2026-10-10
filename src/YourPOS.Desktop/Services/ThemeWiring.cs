using System.ComponentModel;
using System.Windows;
using YourPOS.Desktop.Controls;
using YourPOS.Desktop.Themes;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop.Services;

/// <summary>
/// Connects the runtime state to the design system's swap points (DESIGN-SYSTEM §13.3, §14.2): the Arabic line-height
/// overlay follows the UI language, the high-contrast brushes follow the Windows High Contrast setting, and the money
/// controls follow the store currency. Created once by <c>App</c> after the host started; lives for the process.
/// </summary>
internal sealed class ThemeWiring : IDisposable
{
    private readonly ILocalizationService _localization;
    private readonly IDisplaySettings _display;
    private readonly ResourceDictionary _resources;

    public ThemeWiring(ILocalizationService localization, IDisplaySettings display, ResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(resources);
        _localization = localization;
        _display = display;
        _resources = resources;

        _localization.LanguageChanged += OnLanguageChanged;
        _display.PropertyChanged += OnDisplayChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;

        ApplyLanguage();
        ApplyHighContrast();
        DisplayFormatSource.Currency = _display.Currency;
    }

    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _display.PropertyChanged -= OnDisplayChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => OnUi(ApplyLanguage);

    private void OnDisplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(IDisplaySettings.Currency))
        {
            OnUi(() => DisplayFormatSource.Currency = _display.Currency);
        }
    }

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            OnUi(ApplyHighContrast);
        }
    }

    private void ApplyLanguage() => ThemeResources.ApplyLanguage(_resources, _localization.IsRightToLeft);

    private void ApplyHighContrast() => ThemeResources.ApplyHighContrast(_resources, SystemParameters.HighContrast);

    private static void OnUi(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
