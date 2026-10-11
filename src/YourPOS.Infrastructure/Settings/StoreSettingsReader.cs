using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Domain.Common;
using YourPOS.Infrastructure.Persistence;

namespace YourPOS.Infrastructure.Settings;

/// <summary>
/// <see cref="IStoreSettings"/> over <c>pos.application_settings</c> (DATABASE.md §11). Each call reads its section once
/// (AsNoTracking; scoped, so one read per dispatch). A missing row, an unreadable document, or a missing, mistyped or
/// out-of-range property falls back to the seeded value of THAT property (<see cref="InventoryDefaults.Seeded"/>,
/// <see cref="TaxDefaults.Seeded"/>) and logs a Warning naming the section and property; it never throws for bad data.
/// </summary>
public sealed partial class StoreSettingsReader(PosDbContext context, ILogger<StoreSettingsReader> logger) : IStoreSettings
{
    internal const string InventorySection = "inventory";
    internal const string TaxSection = "tax";

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly ILogger<StoreSettingsReader> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<InventoryDefaults> GetInventoryDefaultsAsync(CancellationToken ct)
    {
        var seeded = InventoryDefaults.Seeded;
        using var document = await ReadSectionAsync(InventorySection, ct).ConfigureAwait(false);
        if (document is null)
        {
            return seeded;
        }

        var root = document.RootElement;
        var allowNegative = ReadBoolean(root, InventorySection, "allowNegativeStock", seeded.AllowNegativeStock);
        var defaultMinStock = ReadDecimal(
            root, InventorySection, "defaultMinStock", value => value >= 0m && Quantity.IsValid(value), seeded.DefaultMinStock.Value);
        return new InventoryDefaults(allowNegative, new Quantity(defaultMinStock));
    }

    public async Task<TaxDefaults> GetTaxDefaultsAsync(CancellationToken ct)
    {
        var seeded = TaxDefaults.Seeded;
        using var document = await ReadSectionAsync(TaxSection, ct).ConfigureAwait(false);
        if (document is null)
        {
            return seeded;
        }

        var root = document.RootElement;
        var enabled = ReadBoolean(root, TaxSection, "enabled", seeded.Enabled);
        var pricesIncludeTax = ReadBoolean(root, TaxSection, "pricesIncludeTax", seeded.PricesIncludeTax);
        var rate = ReadDecimal(root, TaxSection, "defaultRatePercent", Percentage.IsValid, seeded.DefaultRate.Value);
        return new TaxDefaults(enabled, pricesIncludeTax, new Percentage(rate));
    }

    /// <summary>The section document, or null (logged) when the row is missing or its value is not a JSON object.</summary>
    private async Task<JsonDocument?> ReadSectionAsync(string key, CancellationToken ct)
    {
        var value = await _context.ApplicationSettings.AsNoTracking()
            .Where(setting => setting.Key == key)
            .Select(setting => setting.Value)
            .SingleOrDefaultAsync(ct).ConfigureAwait(false);
        if (value is null)
        {
            LogSectionMissing(_logger, key);
            return null;
        }

        JsonDocument? document = null;
        try
        {
            document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }
        }
        catch (JsonException)
        {
            // Reported below; the value itself is never logged.
        }

        document?.Dispose();
        LogSectionUnreadable(_logger, key);
        return null;
    }

    private bool ReadBoolean(JsonElement section, string key, string property, bool fallback)
    {
        if (section.TryGetProperty(property, out var element) && element.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return element.GetBoolean();
        }

        LogPropertyInvalid(_logger, key, property, fallback);
        return fallback;
    }

    private decimal ReadDecimal(JsonElement section, string key, string property, Func<decimal, bool> isValid, decimal fallback)
    {
        if (section.TryGetProperty(property, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetDecimal(out var value)
            && isValid(value))
        {
            return value;
        }

        LogPropertyInvalid(_logger, key, property, fallback);
        return fallback;
    }

    [LoggerMessage(EventId = 2401, Level = LogLevel.Warning,
        Message = "Settings section {Section} is missing; the seeded defaults are used")]
    private static partial void LogSectionMissing(ILogger logger, string section);

    [LoggerMessage(EventId = 2402, Level = LogLevel.Warning,
        Message = "Settings section {Section} is not a readable JSON object; the seeded defaults are used")]
    private static partial void LogSectionUnreadable(ILogger logger, string section);

    [LoggerMessage(EventId = 2403, Level = LogLevel.Warning,
        Message = "Settings property {Section}.{Property} is missing or invalid; the seeded default {Fallback} is used")]
    private static partial void LogPropertyInvalid(ILogger logger, string section, string property, object fallback);
}
