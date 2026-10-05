using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Infrastructure.Logging;

namespace YourPOS.Infrastructure.Persistence.Audit;

/// <summary>
/// Serializes audit metadata to the language-neutral jsonb of <c>audit_logs.metadata</c> (DATABASE.md §3.10, U1):
/// money/quantities/percentages as JSON numbers, identifier value objects as strings, enums as their UPPER_SNAKE codes,
/// document numbers in display form. Keys that look sensitive (the logging redaction vocabulary plus <c>Hash</c>) are
/// masked at every depth — top-level keys before serialization, and every property of nested dictionaries, objects and
/// array elements after it — so a secret cannot slip in through a nested payload: metadata must never contain secrets
/// (SECURITY.md §13.2). Per-event allow-lists are a feature-phase concern.
/// </summary>
public static class AuditMetadataSerializer
{
    public const string ActorKey = "actor";
    public const string SystemActor = "system";

    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>The jsonb object text, or null when there is no metadata.</summary>
    public static string? Serialize(IReadOnlyDictionary<string, object?>? metadata)
    {
        if (metadata is null || metadata.Count == 0)
        {
            return null;
        }

        var safe = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in metadata)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key, nameof(metadata));
            safe[key] = IsSensitiveKey(key) ? SensitivePropertyNames.Mask : value;
        }

        var node = JsonSerializer.SerializeToNode(safe, Options);
        MaskNested(node);
        return node?.ToJsonString(Options);
    }

    public static bool IsSensitiveKey(string key)
        => SensitivePropertyNames.IsSensitive(key) || key.Contains("Hash", StringComparison.OrdinalIgnoreCase);

    /// <summary>Masks sensitive property names inside nested objects and arrays (the top level was masked before serialization).</summary>
    private static void MaskNested(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(property => property.Key).ToList())
                {
                    if (IsSensitiveKey(name))
                    {
                        obj[name] = SensitivePropertyNames.Mask;
                    }
                    else
                    {
                        MaskNested(obj[name]);
                    }
                }

                break;
            case JsonArray array:
                foreach (var element in array)
                {
                    MaskNested(element);
                }

                break;
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.General)
        {
            WriteIndented = false,
            NumberHandling = JsonNumberHandling.Strict,
        };
        options.Converters.Add(new MoneyJsonConverter());
        options.Converters.Add(new QuantityJsonConverter());
        options.Converters.Add(new PercentageJsonConverter());
        options.Converters.Add(new StringValueJsonConverter<Sku>(value => value.Value));
        options.Converters.Add(new StringValueJsonConverter<BarcodeValue>(value => value.Value));
        options.Converters.Add(new StringValueJsonConverter<Username>(value => value.Value));
        options.Converters.Add(new StringValueJsonConverter<DocumentNumber>(value => value.Format()));
        options.Converters.Add(new EnumCodeJsonConverterFactory());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    private sealed class MoneyJsonConverter : JsonConverter<Money>
    {
        public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetDecimal());

        public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Amount);
    }

    private sealed class QuantityJsonConverter : JsonConverter<Quantity>
    {
        public override Quantity Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetDecimal());

        public override void Write(Utf8JsonWriter writer, Quantity value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
    }

    private sealed class PercentageJsonConverter : JsonConverter<Percentage>
    {
        public override Percentage Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetDecimal());

        public override void Write(Utf8JsonWriter writer, Percentage value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
    }

    private sealed class StringValueJsonConverter<T>(Func<T, string> format) : JsonConverter<T>
    {
        private readonly Func<T, string> _format = format;

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException("Audit metadata is write-only.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(_format(value));
    }

    private sealed class EnumCodeJsonConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
            => (JsonConverter)Activator.CreateInstance(typeof(EnumCodeJsonConverter<>).MakeGenericType(typeToConvert))!;
    }

    private sealed class EnumCodeJsonConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => EnumCode.Parse<TEnum>(reader.GetString() ?? string.Empty);

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
            => writer.WriteStringValue(Enum.IsDefined(value) ? EnumCode.ToCode(value) : value.ToString());
    }
}
