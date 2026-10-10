using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop.Localization;

/// <summary>
/// Static access point for XAML markup extensions (<see cref="TrExtension"/>, <see cref="TrBindingExtension"/>), which
/// WPF instantiates outside DI. The composition root sets it once, to the DI singleton, before any window is created.
/// Code other than markup extensions and converters takes <see cref="ILocalizationService"/> by injection instead.
/// </summary>
public static class LocalizationSource
{
    public static ILocalizationService? Instance { get; private set; }

    public static void Initialize(ILocalizationService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        Instance = service;
    }
}
