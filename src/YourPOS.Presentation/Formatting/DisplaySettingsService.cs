using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Messaging;
using YourPOS.Application.Settings;

namespace YourPOS.Presentation.Formatting;

/// <summary>
/// <see cref="IDisplaySettings"/> loaded by <see cref="GetDisplaySettingsQuery"/> (P3-D4): neutral currency, empty store
/// name and English until <see cref="ReloadAsync"/> succeeds. Raises <c>PropertyChanged</c> on every reload so formatted
/// values re-render. A failed load keeps the previous values and is logged (the shell still starts).
/// </summary>
public sealed partial class DisplaySettingsService(IDispatcher dispatcher, ILogger<DisplaySettingsService> logger)
    : ObservableObject, IDisplaySettings
{
    [ObservableProperty]
    private string _storeName = string.Empty;

    [ObservableProperty]
    private CurrencyFormat _currency = CurrencyFormat.Neutral;

    [ObservableProperty]
    private string _defaultUiLanguage = DisplaySettingsDto.DefaultLanguage;

    /// <summary>Loads the settings. Returns false (and keeps the previous values) when the query failed.</summary>
    public async Task<bool> ReloadAsync(CancellationToken ct = default)
    {
        var result = await dispatcher.QueryAsync(new GetDisplaySettingsQuery(), ct);
        if (result.IsFailure)
        {
            LogReloadFailed(result.Error!.Code);
            return false;
        }

        var dto = result.Value;
        StoreName = dto.StoreName;
        DefaultUiLanguage = dto.DefaultUiLanguage;
        Currency = new CurrencyFormat(
            dto.Currency.Code,
            dto.Currency.Symbol,
            dto.Currency.SymbolPlacement == CurrencySymbolPlacement.Suffix ? CurrencySymbolPosition.Suffix : CurrencySymbolPosition.Prefix,
            dto.Currency.MinorUnits,
            dto.Currency.DecimalSeparator,
            dto.Currency.GroupSeparator);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Display settings could not be loaded ({Code}); keeping the current values.")]
    private partial void LogReloadFailed(string code);
}
