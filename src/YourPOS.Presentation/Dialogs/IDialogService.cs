namespace YourPOS.Presentation.Dialogs;

/// <summary>
/// The only way a ViewModel asks the user something (no <c>MessageBox</c>, DESIGN-SYSTEM §7.8). Dialogs are in-window
/// overlays, shown one at a time. Use only for destructive or financial confirmations, protected authorization and
/// short blocking choices; errors and successes go inline or to the status bar.
/// </summary>
public interface IDialogService
{
    /// <summary>True while any dialog is open or queued.</summary>
    bool IsDialogOpen { get; }

    /// <summary>Asks a yes/no question; false on cancel/Esc.</summary>
    Task<bool> ConfirmAsync(ConfirmRequest request, CancellationToken ct = default);

    /// <summary>Asks for one line of text; <see langword="null"/> on cancel.</summary>
    Task<string?> PromptAsync(PromptRequest request, CancellationToken ct = default);

    /// <summary>Cancels every open and queued dialog (session lock / sign out).</summary>
    void CancelAll();

    /// <summary>Shows a custom dialog and awaits its result (<see langword="default"/> after cancel).</summary>
    Task<TResult?> ShowAsync<TResult>(DialogViewModel<TResult> dialog, CancellationToken ct = default);
}
