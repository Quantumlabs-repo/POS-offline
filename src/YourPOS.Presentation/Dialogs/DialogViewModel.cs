using CommunityToolkit.Mvvm.ComponentModel;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Dialogs;

/// <summary>Dialog widths (DESIGN-SYSTEM §7.8): 440 for a confirmation, 560 for a form dialog.</summary>
public enum DialogSize
{
    Confirm,
    Form,
}

/// <summary>
/// Base of every dialog ViewModel (DESIGN-SYSTEM §7.8). Dialogs are in-window overlays hosted by
/// <see cref="DialogHostViewModel"/>; the view for each dialog type is an implicit DataTemplate in Desktop.
/// </summary>
public abstract partial class DialogViewModel : ObservableObject
{
    protected DialogViewModel(LocalizedText title, DialogSize size)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
        Size = size;
    }

    /// <summary>Phrased as the action or question ("Cancel this sale?"). Rendered with <c>{loc:TrBinding Title}</c>.</summary>
    public LocalizedText Title { get; }

    public DialogSize Size { get; }

    /// <summary>True while the dialog's work runs: the view disables its buttons (a button may also show its own busy glyph).</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>
    /// Whether Enter and Esc choose the safe option and initial focus lands on it (destructive confirmations,
    /// DESIGN-SYSTEM §7.8). Views read it to place initial focus.
    /// </summary>
    public virtual bool DefaultIsSafe => false;

    /// <summary>True once the dialog has produced its result (closed or cancelled).</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Raised once, when the dialog closes. The host removes it and shows the next queued dialog.</summary>
    internal event EventHandler? Closed;

    /// <summary>Esc / the title-bar-less "close": completes the dialog with its default (cancel) result.</summary>
    public abstract void Cancel();

    /// <summary>Marks the dialog closed and notifies the host; returns false when it was already closed.</summary>
    protected bool MarkClosed()
    {
        if (IsClosed)
        {
            return false;
        }

        IsClosed = true;
        OnPropertyChanged(nameof(IsClosed));
        return true;
    }

    protected void RaiseClosed() => Closed?.Invoke(this, EventArgs.Empty);
}

/// <summary>A dialog that produces a <typeparamref name="TResult"/> (default value = cancelled).</summary>
public abstract class DialogViewModel<TResult> : DialogViewModel
{
    private readonly TaskCompletionSource<TResult?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected DialogViewModel(LocalizedText title, DialogSize size)
        : base(title, size)
    {
    }

    /// <summary>Completes when the dialog closes: the value passed to <see cref="Close"/>, or <see langword="default"/> after <see cref="Cancel"/>.</summary>
    public Task<TResult?> Result => _result.Task;

    /// <summary>Closes the dialog with <paramref name="result"/>. A second call is ignored.</summary>
    public void Close(TResult result)
    {
        if (MarkClosed())
        {
            _result.TrySetResult(result);
            RaiseClosed();
        }
    }

    /// <summary>Closes the dialog with the cancelled result (<see langword="default"/>). A second call is ignored.</summary>
    public override void Cancel()
    {
        if (MarkClosed())
        {
            _result.TrySetResult(default);
            RaiseClosed();
        }
    }
}
