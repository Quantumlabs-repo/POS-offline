using Serilog.Core;
using Serilog.Events;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// Final redaction pass over every event (registered last): masks scalar event properties named like secrets, nested
/// structure members and dictionary entries named like secrets, and <c>Password=…</c> fragments inside string values.
/// Catches what the destructuring policy cannot see (plain <c>{Password}</c> placeholders, scope dictionaries).
/// </summary>
public sealed class SensitivePropertyRedactionEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        List<LogEventProperty>? replacements = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            var redacted = SensitivePropertyNames.IsSensitive(name) ? new ScalarValue(SensitivePropertyNames.Mask) : Redact(value);
            if (!ReferenceEquals(redacted, value))
            {
                (replacements ??= []).Add(new LogEventProperty(name, redacted));
            }
        }

        if (replacements is null)
        {
            return;
        }

        foreach (var property in replacements)
        {
            logEvent.AddOrUpdateProperty(property);
        }
    }

    /// <summary>Returns the same instance when nothing needed masking.</summary>
    internal static LogEventPropertyValue Redact(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var masked = SensitivePropertyNames.MaskInlineSecrets(text);
                return ReferenceEquals(masked, text) || masked == text ? value : new ScalarValue(masked);

            case StructureValue structure:
            {
                var changed = false;
                var properties = new List<LogEventProperty>();
                foreach (var property in structure.Properties)
                {
                    var redacted = SensitivePropertyNames.IsSensitive(property.Name)
                        ? new ScalarValue(SensitivePropertyNames.Mask)
                        : Redact(property.Value);
                    changed |= !ReferenceEquals(redacted, property.Value);
                    properties.Add(ReferenceEquals(redacted, property.Value) ? property : new LogEventProperty(property.Name, redacted));
                }

                return changed ? new StructureValue(properties, structure.TypeTag) : value;
            }

            case DictionaryValue dictionary:
            {
                var changed = false;
                var entries = new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>();
                foreach (var (key, entryValue) in dictionary.Elements)
                {
                    var redacted = key.Value is string keyName && SensitivePropertyNames.IsSensitive(keyName)
                        ? new ScalarValue(SensitivePropertyNames.Mask)
                        : Redact(entryValue);
                    changed |= !ReferenceEquals(redacted, entryValue);
                    entries.Add(new(key, redacted));
                }

                return changed ? new DictionaryValue(entries) : value;
            }

            case SequenceValue sequence:
            {
                var changed = false;
                var elements = new List<LogEventPropertyValue>();
                foreach (var element in sequence.Elements)
                {
                    var redacted = Redact(element);
                    changed |= !ReferenceEquals(redacted, element);
                    elements.Add(redacted);
                }

                return changed ? new SequenceValue(elements) : value;
            }

            default:
                return value;
        }
    }
}
