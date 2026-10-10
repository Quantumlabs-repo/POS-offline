using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Dialogs;

/// <summary>Single-line input dialog; the result is the entered text or <see langword="null"/> when cancelled.</summary>
public sealed partial class PromptDialogViewModel : DialogViewModel<string>
{
    private readonly Func<string, LocalizedText?>? _validate;

    public PromptDialogViewModel(PromptRequest request)
        : base(Require(request).Title, DialogSize.Form)
    {
        Label = request.Label;
        ConfirmLabel = request.ConfirmLabel;
        CancelLabel = request.CancelLabel;
        MaxLength = request.MaxLength;
        Direction = request.Direction;
        _validate = request.Validate;
        _text = request.InitialValue;
    }

    public LocalizedText Label { get; }

    public LocalizedText ConfirmLabel { get; }

    public LocalizedText CancelLabel { get; }

    public int MaxLength { get; }

    public PromptInputDirection Direction { get; }

    [ObservableProperty]
    private string _text;

    /// <summary>The validation message shown under the field (re-rendered on a language switch); null when valid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private LocalizedText? _error;

    public bool HasError => Error is not null;

    partial void OnTextChanged(string value)
    {
        // A pending error clears as soon as the user edits; validation runs again on commit (DESIGN-SYSTEM §7.12).
        Error = null;
    }

    [RelayCommand]
    private void Submit()
    {
        var value = Text ?? string.Empty;
        var error = _validate?.Invoke(value);
        if (error is not null)
        {
            Error = error;
            return;
        }

        Close(value);
    }

    [RelayCommand]
    private void Dismiss() => Cancel();

    private static PromptRequest Require(PromptRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request;
    }
}
