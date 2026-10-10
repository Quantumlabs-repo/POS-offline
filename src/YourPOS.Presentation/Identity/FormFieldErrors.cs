using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>Reads the first text for a field out of a presented validation error.</summary>
internal static class FormFieldErrors
{
    public static LocalizedText? First(this PresentedError presented, string field)
        => presented.Fields.TryGetValue(field, out var texts) && texts.Count > 0 ? texts[0] : null;

    /// <summary>The first text of any field whose name starts with <paramref name="prefix"/> (dotted paths of a nested record).</summary>
    public static LocalizedText? FirstUnder(this PresentedError presented, string prefix)
        => presented.Fields.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal) && pair.Value.Count > 0)
            .Select(pair => pair.Value[0]).FirstOrDefault();

    public static LocalizedText Required(string key) => LocalizedText.Of(key);
}
