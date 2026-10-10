using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Errors;

/// <summary>
/// Content of the minimal error notice window used by the global handlers and startup failures (ARCHITECTURE §13.4).
/// All text is keys; <see cref="Reference"/> is technical data (correlation id or the invalid setting) shown as an LTR run.
/// </summary>
public sealed record ErrorNoticeViewModel(
    LocalizedText Title,
    LocalizedText Message,
    LocalizedText? ReferenceLabel = null,
    string? Reference = null)
{
    public bool HasReference => ReferenceLabel is not null && !string.IsNullOrWhiteSpace(Reference);

    public static ErrorNoticeViewModel Unexpected(string correlationId) => new(
        LocalizedText.Of("Error.Unexpected.Title"),
        LocalizedText.Of("Error.Unexpected.Message"),
        LocalizedText.Of("Error.Unexpected.CorrelationId.Label"),
        correlationId);

    public static ErrorNoticeViewModel RepeatedUnexpected(string correlationId) => new(
        LocalizedText.Of("Error.Unexpected.Title"),
        LocalizedText.Of("Error.Unexpected.Shutdown.Message"),
        LocalizedText.Of("Error.Unexpected.CorrelationId.Label"),
        correlationId);

    public static ErrorNoticeViewModel StartupFailed(string correlationId) => new(
        LocalizedText.Of("Error.Unexpected.Title"),
        LocalizedText.Of("Startup.Failed.Message"),
        LocalizedText.Of("Error.Unexpected.CorrelationId.Label"),
        correlationId);

    public static ErrorNoticeViewModel ConfigurationError(string invalidSetting) => new(
        LocalizedText.Of("Startup.ConfigurationError.Title"),
        LocalizedText.Of("Startup.ConfigurationError.Message"),
        LocalizedText.Of("Startup.ConfigurationError.Key.Label"),
        invalidSetting);
}
