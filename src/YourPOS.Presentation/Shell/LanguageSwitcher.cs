using Microsoft.Extensions.Logging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>One entry of the Language submenu. Names are always in their own script (DESIGN-SYSTEM §13.11).</summary>
public sealed record LanguageOption(string Code, LocalizedText Name, bool IsCurrent);

/// <summary>
/// The runtime language switch (DESIGN-SYSTEM §13.11): instant, no restart, no navigation (screens keep their
/// ViewModel instances; only the localization service flips). Refused while a dialog is open. The chosen language is
/// handed to <see cref="ILanguagePreferenceStore"/> (Phase 4 saves it as the user's preference).
/// </summary>
public sealed partial class LanguageSwitcher(
    ILocalizationService localization,
    DialogHostViewModel dialogs,
    ILanguagePreferenceStore preferences,
    ILogger<LanguageSwitcher> logger)
{
    /// <summary>False while a dialog is open (the language switch is unreachable then).</summary>
    public bool CanSwitch => !dialogs.IsDialogOpen;

    public IReadOnlyList<LanguageOption> Options => [.. SupportedLanguages.All.Select(code => new LanguageOption(
        code,
        LocalizedText.Of(code == SupportedLanguages.Arabic ? "Language.Arabic" : "Language.English"),
        string.Equals(localization.CurrentLanguage, code, StringComparison.Ordinal)))];

    /// <summary>Switches to <paramref name="language"/> (<c>en</c> | <c>ar</c>); returns false when refused (dialog open, unsupported).</summary>
    public async Task<bool> SwitchAsync(string language, CancellationToken ct = default)
    {
        var code = SupportedLanguages.Normalize(language);
        if (code is null || !CanSwitch)
        {
            return false;
        }

        if (!string.Equals(localization.CurrentLanguage, code, StringComparison.Ordinal))
        {
            localization.SetLanguage(code);
        }

        try
        {
            await preferences.SaveAsync(code, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed preference save must not undo the visible switch.
            LogSaveFailed(exception, code);
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The language preference {Language} could not be saved.")]
    private partial void LogSaveFailed(Exception exception, string language);
}
