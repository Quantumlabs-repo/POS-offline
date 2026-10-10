using System.Globalization;
using System.Text;

namespace YourPOS.Presentation.Localization;

/// <summary>
/// Fills resource templates. Placeholders are <c>{name}</c> (named, preferred: DESIGN-SYSTEM §13.10) or <c>{0}</c>
/// (positional), optionally with a format: <c>{quantity:0.###}</c>. <c>{{</c> and <c>}}</c> are literal braces.
/// Argument rendering:
/// <list type="bullet">
/// <item>enum values are localized through <c>Enum.{Type}.{Value}</c>;</item>
/// <item>numbers and dates use the formatting culture (Western digits, Gregorian);</item>
/// <item>numbers, dates and <see cref="LtrText"/> are wrapped in LTR isolates when the UI is right-to-left;</item>
/// <item>a nested <see cref="LocalizedText"/> is rendered through <c>formatNested</c> (key, arguments and plural
/// category) when given, otherwise by its key alone;</item>
/// <item>an unresolved placeholder is left visible as <c>{name}</c> and reported, never an exception.</item>
/// </list>
/// </summary>
public static class TemplateFormatter
{
    public static string Format(
        string template,
        IReadOnlyDictionary<string, object>? named,
        IReadOnlyList<object?>? positional,
        CultureInfo culture,
        bool isolateLtrRuns,
        Func<string, string> localizeKey,
        Action<string>? onMissingPlaceholder = null,
        Func<LocalizedText, string>? formatNested = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(localizeKey);

        if (template.IndexOf('{', StringComparison.Ordinal) < 0 && template.IndexOf('}', StringComparison.Ordinal) < 0)
        {
            return template;
        }

        var result = new StringBuilder(template.Length + 16);
        var i = 0;
        while (i < template.Length)
        {
            var c = template[i];
            if (c == '{' && i + 1 < template.Length && template[i + 1] == '{')
            {
                result.Append('{');
                i += 2;
                continue;
            }

            if (c == '}' && i + 1 < template.Length && template[i + 1] == '}')
            {
                result.Append('}');
                i += 2;
                continue;
            }

            var close = c == '{' ? template.IndexOf('}', i + 1) : -1;
            if (close < 0)
            {
                result.Append(c);
                i++;
                continue;
            }

            var token = template.Substring(i + 1, close - i - 1);
            var colon = token.IndexOf(':', StringComparison.Ordinal);
            var name = colon < 0 ? token : token[..colon];
            var format = colon < 0 ? null : token[(colon + 1)..];

            if (TryResolve(name, named, positional, out var value))
            {
                result.Append(Render(value, format, culture, isolateLtrRuns, localizeKey, formatNested));
            }
            else
            {
                onMissingPlaceholder?.Invoke(name);
                result.Append('{').Append(token).Append('}');
            }

            i = close + 1;
        }

        return result.ToString();
    }

    private static bool TryResolve(
        string name, IReadOnlyDictionary<string, object>? named, IReadOnlyList<object?>? positional, out object? value)
    {
        if (named is not null && named.TryGetValue(name, out var namedValue))
        {
            value = namedValue;
            return true;
        }

        if (positional is not null
            && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            && index < positional.Count)
        {
            value = positional[index];
            return true;
        }

        value = null;
        return false;
    }

    private static string Render(
        object? value,
        string? format,
        CultureInfo culture,
        bool isolate,
        Func<string, string> localizeKey,
        Func<LocalizedText, string>? formatNested)
    {
        switch (value)
        {
            case null:
                return string.Empty;
            case string text:
                return text;
            case LtrText ltr:
                return isolate ? BidiIsolation.Wrap(ltr.Value) : ltr.Value;
            case LocalizedText nested:
                return formatNested is null ? localizeKey(nested.Key) : formatNested(nested);
            case Enum enumValue:
                return localizeKey(LocalizedText.EnumKey(enumValue));
            case IFormattable formattable:
                var rendered = formattable.ToString(format, culture);
                return isolate ? BidiIsolation.Wrap(rendered) : rendered;
            default:
                return Convert.ToString(value, culture) ?? string.Empty;
        }
    }
}
