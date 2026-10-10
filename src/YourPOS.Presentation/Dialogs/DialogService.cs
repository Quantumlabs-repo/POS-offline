namespace YourPOS.Presentation.Dialogs;

/// <summary><see cref="IDialogService"/> over the overlay state of <see cref="DialogHostViewModel"/>.</summary>
public sealed class DialogService(DialogHostViewModel host) : IDialogService
{
    public bool IsDialogOpen => host.IsDialogOpen;

    public async Task<bool> ConfirmAsync(ConfirmRequest request, CancellationToken ct = default)
        => await ShowAsync(new ConfirmDialogViewModel(request), ct);

    public Task<string?> PromptAsync(PromptRequest request, CancellationToken ct = default)
        => ShowAsync(new PromptDialogViewModel(request), ct);

    public void CancelAll() => host.CancelAll();

    public Task<TResult?> ShowAsync<TResult>(DialogViewModel<TResult> dialog, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return host.PresentAsync(dialog, ct);
    }
}
