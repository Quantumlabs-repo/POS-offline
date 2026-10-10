using System.Globalization;
using YourPOS.Application.Common;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Errors;

/// <summary>
/// Maps a language-neutral <see cref="Error"/> to localized text (ARCHITECTURE §13.3): the message is
/// <see cref="Error.MessageKey"/> (default <c>Error.{Code}</c>) formatted with <see cref="Error.Args"/>.
/// This is the static text mapping only; the category-specific presentation (inline field errors, banners, blocking
/// database screen, non-blocking printer warning, Unexpected dialog) is a Presentation service built on top of it.
/// </summary>
public static class ErrorText
{
    /// <summary>The <see cref="Error.Args"/> entry in which <c>CorrelationBehavior</c> puts the dispatch correlation id.</summary>
    public const string CorrelationIdArgument = "CorrelationId";

    public static LocalizedText ToText(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var key = string.IsNullOrWhiteSpace(error.MessageKey) ? Error.MessageKeyFor(error.Code) : error.MessageKey;
        return new LocalizedText(key, IsolateCodeArguments(error.Args));
    }

    /// <summary>
    /// Phase 1 carry-over "LTR-isolate code arguments in RTL": a string argument that looks like a code or identifier is
    /// rendered as an <see cref="LtrText"/> run, so "S-000123" or "5449000000996" keeps its glyph order inside an Arabic
    /// sentence. A string is a code when it has no whitespace, at least 3 characters from <c>[A-Za-z0-9._:/#-]</c> only,
    /// and at least one digit (so SKUs, barcodes, receipt numbers, GUIDs and reference ids qualify, while a plain
    /// name such as "Fanta" or an Arabic name stays ordinary user text). Other values pass through unchanged.
    /// </summary>
    public static IReadOnlyDictionary<string, object>? IsolateCodeArguments(IReadOnlyDictionary<string, object>? args)
    {
        if (args is null || args.Count == 0)
        {
            return args;
        }

        // Identity is preserved when nothing needs isolating (the common case).
        if (!args.Values.Any(value => value is string text && LooksLikeCode(text)))
        {
            return args;
        }

        var result = new Dictionary<string, object>(args.Count, StringComparer.Ordinal);
        foreach (var (name, value) in args)
        {
            result[name] = value is string text && LooksLikeCode(text) ? new LtrText(text) : value;
        }

        return result;
    }

    /// <summary>See <see cref="IsolateCodeArguments"/>.</summary>
    public static bool LooksLikeCode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length < 3)
        {
            return false;
        }

        var hasDigit = false;
        foreach (var c in text)
        {
            if (c is >= '0' and <= '9')
            {
                hasDigit = true;
            }
            else if (!(c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '.' or '_' or ':' or '/' or '#' or '-'))
            {
                return false;
            }
        }

        return hasDigit;
    }

    public static LocalizedText CategoryText(ErrorCategory category) => LocalizedText.ForEnum(category);

    /// <summary>Field errors are codes too (§13.1); each maps to <c>Error.{code}</c>.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<LocalizedText>> FieldTexts(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.FieldErrors is null)
        {
            return new Dictionary<string, IReadOnlyList<LocalizedText>>(StringComparer.Ordinal);
        }

        return error.FieldErrors.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<LocalizedText>)[.. pair.Value.Select(code => new LocalizedText(Error.MessageKeyFor(code)))],
            StringComparer.Ordinal);
    }

    /// <summary>
    /// The support reference of an error (the pipeline correlation id, shown as an LTR run in the Unexpected notice), or
    /// <see langword="null"/> when the error carries none.
    /// </summary>
    public static string? CorrelationId(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Args is null || !error.Args.TryGetValue(CorrelationIdArgument, out var value))
        {
            return null;
        }

        var text = value switch
        {
            Guid guid => guid.ToString("D", CultureInfo.InvariantCulture),
            string s => s,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
