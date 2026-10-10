using YourPOS.Application.Common;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Errors;

/// <summary>What <see cref="IErrorPresenter.Present"/> did besides returning the inline text.</summary>
public enum ErrorPresentationOutcome
{
    /// <summary>Only the returned inline text and/or field errors; nothing global.</summary>
    InlineOnly,

    /// <summary>A persistent status-bar condition was set (printer or cash drawer unavailable).</summary>
    StatusCondition,

    /// <summary>The database was marked unavailable (the status bar indicator and the re-check loop take over).</summary>
    DatabaseUnavailable,

    /// <summary>The Unexpected dialog with the correlation id was queued.</summary>
    UnexpectedDialog,
}

/// <summary>The result of presenting an <see cref="Error"/> (ARCHITECTURE §13.3).</summary>
/// <param name="Inline">Text for the caller to show inline (panel alert or form summary); null for pure field validation.</param>
/// <param name="Fields">Field name to field error texts (Validation errors).</param>
/// <param name="Outcome">The global side effect, if any.</param>
/// <param name="ConditionKey">The status condition that was set, so the caller can clear it after a later success.</param>
public sealed record PresentedError(
    LocalizedText? Inline,
    IReadOnlyDictionary<string, IReadOnlyList<LocalizedText>> Fields,
    ErrorPresentationOutcome Outcome,
    string? ConditionKey = null);

/// <summary>Turns a categorized <see cref="Error"/> into the right presentation (ARCHITECTURE §13.3).</summary>
public interface IErrorPresenter
{
    PresentedError Present(Error error);
}

/// <summary>Stable status-condition keys used by the error presenter.</summary>
public static class ErrorConditionKeys
{
    public const string Printer = "device.receipt-printer.failure";
    public const string CashDrawer = "device.cash-drawer.failure";
}
