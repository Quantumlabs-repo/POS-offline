using System.Collections.Concurrent;
using System.Reflection;
using Serilog.Core;
using Serilog.Events;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// Destructuring policy (ARCHITECTURE §14): an object destructured with <c>{@Value}</c> whose type has a property named
/// like a secret is captured with that property masked, and its getter is never invoked. Types without such properties
/// fall through to Serilog's default destructuring.
/// </summary>
public sealed class SensitiveDataDestructuringPolicy : IDestructuringPolicy
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]?> Cache = new();

    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(propertyValueFactory);

        var properties = Cache.GetOrAdd(value.GetType(), PropertiesIfSensitive);
        if (properties is null)
        {
            result = null!;
            return false;
        }

        var captured = new List<LogEventProperty>(properties.Length);
        foreach (var property in properties)
        {
            captured.Add(new LogEventProperty(property.Name, Capture(value, property, propertyValueFactory)));
        }

        result = new StructureValue(captured, value.GetType().Name);
        return true;
    }

    private static LogEventPropertyValue Capture(object owner, PropertyInfo property, ILogEventPropertyValueFactory factory)
    {
        if (SensitivePropertyNames.IsSensitive(property.Name))
        {
            return new ScalarValue(SensitivePropertyNames.Mask);
        }

        try
        {
            return factory.CreatePropertyValue(property.GetValue(owner), destructureObjects: true);
        }
        catch (TargetInvocationException ex)
        {
            return new ScalarValue($"The property accessor threw {ex.InnerException?.GetType().Name}");
        }
    }

    private static PropertyInfo[]? PropertiesIfSensitive(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal))
        {
            return null;
        }

        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetMethod is { IsPublic: true })
            .ToArray();

        return properties.Any(p => SensitivePropertyNames.IsSensitive(p.Name)) ? properties : null;
    }
}
