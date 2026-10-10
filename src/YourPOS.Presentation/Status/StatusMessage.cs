using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Status;

/// <summary>Severity of a status message (DESIGN-SYSTEM §7.9). Success and Info are transient; Warning and Error persist.</summary>
public enum StatusSeverity
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>An action offered inside a status message (for example "Retry print" or "Undo").</summary>
public sealed record StatusAction(LocalizedText Label, Func<Task> Execute);

/// <summary>
/// One message for the status bar message region (DESIGN-SYSTEM §7.9; there are no toasts). <paramref name="KeyHint"/> is an
/// untranslated key name such as <c>Ctrl+Z</c> shown as a key-cap. <paramref name="Duration"/> overrides the 6 s
/// auto-clear of Info/Success messages (for example 10 s for an Undo message); it is ignored for Warning and Error.
/// </summary>
public sealed record StatusMessage(
    LocalizedText Text,
    StatusSeverity Severity,
    StatusAction? Action = null,
    string? KeyHint = null,
    TimeSpan? Duration = null);
