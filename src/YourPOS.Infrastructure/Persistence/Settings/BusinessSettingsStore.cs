using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Records;
using YourPOS.Infrastructure.Persistence.Seed;

namespace YourPOS.Infrastructure.Persistence.Settings;

/// <summary>
/// <see cref="IBusinessSettingsStore"/> over <c>application_settings</c> (DATABASE.md §11): one JSON document per section.
/// Reads never fail because of stored data: a missing section or field falls back to the seeded default
/// (<see cref="InitialReferenceData.DefaultSettings"/>), and a malformed document or invalid value is logged (section and
/// field names only) and replaced by the default. Writes are staged on the scoped context and persisted by the command's
/// SaveChanges, with <c>xmin</c> detecting a concurrent edit.
/// </summary>
public sealed partial class BusinessSettingsStore(PosDbContext context, ILogger<BusinessSettingsStore> logger) : IBusinessSettingsStore
{
    public const string StoreKey = "store";
    public const string CurrencyKey = "currency";
    public const string ReceiptKey = "receipt";
    public const string SecurityKey = "security";

    public const int MinIdleLockMinutes = 1;
    public const int MaxIdleLockMinutes = 60;

    private static readonly IReadOnlyDictionary<string, string> Defaults =
        InitialReferenceData.DefaultSettings.ToDictionary(setting => setting.Key, setting => setting.Json, StringComparer.Ordinal);

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly ILogger<BusinessSettingsStore> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<StoreSettings> GetStoreAsync(CancellationToken ct)
    {
        var stored = await ReadSectionAsync(StoreKey, ct).ConfigureAwait(false);
        var defaults = DefaultSection(StoreKey);

        var language = ReadString(stored, defaults, StoreKey, "defaultUiLanguage");
        if (!UiLanguages.IsSupported(language))
        {
            LogInvalidValue(StoreKey, "defaultUiLanguage");
            language = defaults["defaultUiLanguage"]!.GetValue<string>();
        }

        return new StoreSettings(
            ReadString(stored, defaults, StoreKey, "name"),
            ReadString(stored, defaults, StoreKey, "address"),
            ReadString(stored, defaults, StoreKey, "phone"),
            ReadString(stored, defaults, StoreKey, "timeZone"),
            language);
    }

    public async Task<SecuritySettings> GetSecurityAsync(CancellationToken ct)
    {
        const string field = "idleLockMinutes";
        var stored = await ReadSectionAsync(SecurityKey, ct).ConfigureAwait(false);
        var fallback = DefaultSection(SecurityKey)[field]!.GetValue<int>();
        if (stored?[field] is not { } node)
        {
            return new SecuritySettings(fallback);
        }

        if (node is JsonValue value && value.TryGetValue<int>(out var minutes) && minutes is >= MinIdleLockMinutes and <= MaxIdleLockMinutes)
        {
            return new SecuritySettings(minutes);
        }

        LogInvalidValue(SecurityKey, field);
        return new SecuritySettings(fallback);
    }

    public async Task StageInitialSetupAsync(InitialBusinessSetup setup, Guid updatedByUserId, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(setup.Store);
        ArgumentNullException.ThrowIfNull(setup.Currency);
        ArgumentException.ThrowIfNullOrWhiteSpace(setup.ReceiptLanguage);
        if (updatedByUserId == Guid.Empty)
        {
            throw new ArgumentException("The updating user is required.", nameof(updatedByUserId));
        }

        var store = new JsonObject
        {
            ["name"] = setup.Store.Name,
            ["address"] = setup.Store.Address,
            ["phone"] = setup.Store.Phone,
            ["timeZone"] = setup.Store.TimeZone,
            ["defaultUiLanguage"] = setup.Store.DefaultUiLanguage,
        };

        var storedCurrency = await ReadSectionAsync(CurrencyKey, ct).ConfigureAwait(false);
        var currency = new JsonObject
        {
            ["code"] = setup.Currency.Code,
            ["symbol"] = setup.Currency.Symbol,
            ["symbolPosition"] = setup.Currency.SymbolPosition switch
            {
                CurrencySymbolPosition.Prefix => "prefix",
                CurrencySymbolPosition.Suffix => "suffix",
                _ => throw new ArgumentOutOfRangeException(nameof(setup), setup.Currency.SymbolPosition, "Unknown currency symbol position."),
            },
            ["minorUnits"] = setup.Currency.MinorUnits,
            ["decimalSeparator"] = setup.Currency.DecimalSeparator,
            ["groupSeparator"] = setup.Currency.GroupSeparator,
            ["cashDenominations"] = setup.Currency.CashDenominations is { } denominations
                ? new JsonArray([.. denominations.Select(amount => (JsonNode)JsonValue.Create(amount))])
                : StoredDenominations(storedCurrency),
        };

        var receipt = await ReadSectionAsync(ReceiptKey, ct).ConfigureAwait(false) ?? DefaultSection(ReceiptKey);
        receipt["language"] = setup.ReceiptLanguage;

        var updatedAt = now.ToUniversalTime();
        await StageSectionAsync(StoreKey, store, updatedByUserId, updatedAt, ct).ConfigureAwait(false);
        await StageSectionAsync(CurrencyKey, currency, updatedByUserId, updatedAt, ct).ConfigureAwait(false);
        await StageSectionAsync(ReceiptKey, receipt, updatedByUserId, updatedAt, ct).ConfigureAwait(false);
    }

    /// <summary>The seeded default document of <paramref name="key"/> (a fresh, mutable copy).</summary>
    internal static JsonObject DefaultSection(string key) => JsonNode.Parse(Defaults[key])!.AsObject();

    /// <summary>
    /// The stored section as a JSON object, or null when the row is missing or its document is malformed (logged). A row
    /// already tracked by this scope (e.g. staged earlier in the same command) wins over the database.
    /// </summary>
    private async Task<JsonObject?> ReadSectionAsync(string key, CancellationToken ct)
    {
        var json = _context.ApplicationSettings.Local.FirstOrDefault(setting => setting.Key == key)?.Value
            ?? await _context.ApplicationSettings.AsNoTracking()
                .Where(setting => setting.Key == key)
                .Select(setting => setting.Value)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (json is null)
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(json) is JsonObject section)
            {
                return section;
            }
        }
        catch (JsonException)
        {
            // Falls through: logged below without the document text.
        }

        LogMalformedSection(key);
        return null;
    }

    private string ReadString(JsonObject? stored, JsonObject defaults, string section, string field)
    {
        var fallback = defaults[field]!.GetValue<string>();
        if (stored?[field] is not { } node)
        {
            return fallback;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out var text))
        {
            return text;
        }

        LogInvalidValue(section, field);
        return fallback;
    }

    /// <summary>The stored quick-tender list when it is a valid list of positive amounts, else the seeded default.</summary>
    private JsonArray StoredDenominations(JsonObject? storedCurrency)
    {
        const string field = "cashDenominations";
        if (storedCurrency?[field] is JsonArray stored
            && stored.All(item => item is JsonValue value && value.TryGetValue<decimal>(out var amount) && amount > 0))
        {
            return (JsonArray)stored.DeepClone();
        }

        if (storedCurrency?[field] is not null)
        {
            LogInvalidValue(CurrencyKey, field);
        }

        return DefaultSection(CurrencyKey)[field]!.AsArray().DeepClone().AsArray();
    }

    private async Task StageSectionAsync(string key, JsonObject value, Guid updatedByUserId, DateTimeOffset updatedAt, CancellationToken ct)
    {
        var record = await _context.ApplicationSettings.FindAsync([key], ct).ConfigureAwait(false);
        if (record is null)
        {
            record = new ApplicationSettingRecord { Key = key, SchemaVersion = 1 };
            _context.ApplicationSettings.Add(record);
        }

        record.Value = value.ToJsonString();
        record.UpdatedAt = updatedAt;
        record.UpdatedByUserId = updatedByUserId;
    }

    [LoggerMessage(EventId = 2401, Level = LogLevel.Warning,
        Message = "Business settings section {Section} is not a valid JSON object; the defaults are used")]
    private partial void LogMalformedSection(string section);

    [LoggerMessage(EventId = 2402, Level = LogLevel.Warning,
        Message = "Business setting {Section}.{Field} has an invalid value; the default is used")]
    private partial void LogInvalidValue(string section, string field);
}
