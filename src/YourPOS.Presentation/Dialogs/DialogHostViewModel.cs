using CommunityToolkit.Mvvm.ComponentModel;

namespace YourPOS.Presentation.Dialogs;

/// <summary>
/// The in-window dialog overlay state (DESIGN-SYSTEM §7.8, B10): at most one dialog is current; dialogs never stack, a
/// further request waits in FIFO order until the current one closes. <see cref="IsDialogOpen"/> disables the language
/// switch (DESIGN-SYSTEM §13.11). The language switch keeps an open dialog (the ViewModel instance is untouched).
/// Call from the UI thread.
/// </summary>
public sealed partial class DialogHostViewModel : ObservableObject
{
    private readonly Queue<DialogViewModel> _waiting = new();

    /// <summary>The dialog currently shown, or <see langword="null"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDialogOpen))]
    private DialogViewModel? _current;

    public bool IsDialogOpen => Current is not null;

    /// <summary>Number of requests waiting behind the current dialog.</summary>
    public int WaitingCount => _waiting.Count;

    /// <summary>Shows <paramref name="dialog"/> (immediately or after the ones before it) and awaits its result.</summary>
    public Task<TResult?> PresentAsync<TResult>(DialogViewModel<TResult> dialog, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        if (dialog.IsClosed)
        {
            return dialog.Result;
        }

        dialog.Closed += OnDialogClosed;
        if (Current is null)
        {
            Current = dialog;
        }
        else
        {
            _waiting.Enqueue(dialog);
            OnPropertyChanged(nameof(WaitingCount));
        }

        if (ct.CanBeCanceled)
        {
            ct.Register(dialog.Cancel);
        }

        return dialog.Result;
    }

    /// <summary>
    /// Cancels the current dialog and every queued one (each completes with its cancelled result). Used when the session
    /// locks or ends, so no half-entered dialog (a password field, a sale confirmation) stays visible over the lock screen.
    /// </summary>
    public void CancelAll()
    {
        var pending = new List<DialogViewModel>(_waiting);
        if (Current is { } current)
        {
            pending.Insert(0, current);
        }

        foreach (var dialog in pending)
        {
            dialog.Cancel();
        }
    }

    private void OnDialogClosed(object? sender, EventArgs e)
    {
        var closed = (DialogViewModel)sender!;
        closed.Closed -= OnDialogClosed;
        if (ReferenceEquals(Current, closed))
        {
            Current = NextOpen();
        }

        // A queued dialog that was cancelled before it was shown is simply skipped by NextOpen.
        OnPropertyChanged(nameof(WaitingCount));
    }

    private DialogViewModel? NextOpen()
    {
        while (_waiting.Count > 0)
        {
            var next = _waiting.Dequeue();
            if (!next.IsClosed)
            {
                return next;
            }
        }

        return null;
    }
}
