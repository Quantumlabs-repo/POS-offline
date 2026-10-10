using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Common;
using YourPOS.Application.Messaging;
using YourPOS.Application.Settings;
using YourPOS.Infrastructure.Persistence;

namespace YourPOS.Infrastructure.Settings;

/// <summary>
/// Reads the <c>store</c> and <c>currency</c> rows of <c>application_settings</c> (DATABASE.md §11). Each field falls
/// back to the neutral default when it is missing or invalid, with a warning log naming the section and field (never
/// the value document); malformed JSON never throws. Database failures flow to the pipeline as usual.
/// </summary>
public sealed class GetDisplaySettingsQueryHandler(PosDbContext context, ILogger<GetDisplaySettingsQueryHandler> logger)
    : IQueryHandler<GetDisplaySettingsQuery, DisplaySettingsDto>
{
    private const string StoreKey = "store";
    private const string CurrencyKey = "currency";

    public async Task<Result<DisplaySettingsDto>> HandleAsync(GetDisplaySettingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await context.ApplicationSettings
            .AsNoTracking()
            .Where(setting => setting.Key == StoreKey || setting.Key == CurrencyKey)
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);

        var store = Parse(rows, StoreKey);
        var currency = Parse(rows, CurrencyKey);

        var name = ReadString(store, StoreKey, "name", allowEmpty: true) ?? DisplaySettingsDto.Neutral.StoreName;
        var language = ReadString(store, StoreKey, "defaultUiLanguage", allowEmpty: false);
        if (language is not ("en" or "ar"))
        {
            if (language is not null)
            {
                Warn(StoreKey, "defaultUiLanguage");
            }

            language = DisplaySettingsDto.DefaultLanguage;
        }

        var neutral = CurrencyDisplayDto.Neutral;
        var format = new CurrencyDisplayDto(
            ReadString(currency, CurrencyKey, "code", allowEmpty: true) ?? neutral.Code,
            ReadString(currency, CurrencyKey, "symbol", allowEmpty: true) ?? neutral.Symbol,
            ReadPlacement(currency) ?? neutral.SymbolPlacement,
            ReadMinorUnits(currency) ?? neutral.MinorUnits,
            ReadString(currency, CurrencyKey, "decimalSeparator", allowEmpty: false) ?? neutral.DecimalSeparator,
            ReadString(currency, CurrencyKey, "groupSeparator", allowEmpty: true) ?? neutral.GroupSeparator);

        return Result.Success(new DisplaySettingsDto(name, language, format));
    }

    private JsonElement? Parse(Dictionary<string, string> rows, string key)
    {
        if (!rows.TryGetValue(key, out var json))
        {
            logger.LogWarning("Display settings: section {Section} is missing; using neutral defaults.", key);
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : Invalid(key);
        }
        catch (JsonException)
        {
            return Invalid(key);
        }
    }

    private JsonElement? Invalid(string key)
    {
        logger.LogWarning("Display settings: section {Section} is not a valid JSON object; using neutral defaults.", key);
        return null;
    }

    private string? ReadString(JsonElement? section, string sectionKey, string field, bool allowEmpty)
    {
        if (section is not { } element || !element.TryGetProperty(field, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            Warn(sectionKey, field);
            return null;
        }

        var text = value.GetString();
        if (text is null || (!allowEmpty && text.Length == 0))
        {
            Warn(sectionKey, field);
            return null;
        }

        return text;
    }

    private CurrencySymbolPlacement? ReadPlacement(JsonElement? section)
    {
        var text = ReadString(section, CurrencyKey, "symbolPosition", allowEmpty: false);
        switch (text)
        {
            case null:
                return null;
            case "prefix":
                return CurrencySymbolPlacement.Prefix;
            case "suffix":
                return CurrencySymbolPlacement.Suffix;
            default:
                Warn(CurrencyKey, "symbolPosition");
                return null;
        }
    }

    private int? ReadMinorUnits(JsonElement? section)
    {
        if (section is not { } element || !element.TryGetProperty("minorUnits", out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var units) && units is >= 0 and <= 3)
        {
            return units;
        }

        Warn(CurrencyKey, "minorUnits");
        return null;
    }

    private void Warn(string section, string field)
        => logger.LogWarning("Display settings: {Section}.{Field} is invalid; using the neutral default.", section, field);
}
