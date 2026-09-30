using YourPOS.Application.Common;
using YourPOS.Desktop.Localization;

namespace YourPOS.Desktop.ErrorHandling;

/// <summary>
/// Maps a language-neutral <see cref="Error"/> to localized text (ARCHITECTURE §13.3): the message is
/// <see cref="Error.MessageKey"/> (default <c>Error.{Code}</c>) formatted with <see cref="Error.Args"/>.
/// Phase 1 is text-only; the category-specific presentation (inline field errors, banners, blocking database
/// screen, non-blocking printer warning, Unexpected dialog) is added with the Phase 3 dialog and banner components.
/// </summary>
public static class ErrorPresenter
{
    public static LocalizedText ToText(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var key = string.IsNullOrWhiteSpace(error.MessageKey) ? Error.MessageKeyFor(error.Code) : error.MessageKey;
        return new LocalizedText(key, error.Args);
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
}
