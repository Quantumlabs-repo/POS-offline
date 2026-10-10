using CommunityToolkit.Mvvm.Input;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Errors;

/// <summary>
/// The Unexpected error dialog (DESIGN-SYSTEM §11, ARCHITECTURE §13.3): "Something went wrong. Your data wasn't changed."
/// plus the support reference (the pipeline correlation id, the same id that is in the log) as a selectable LTR value.
/// Never exception text.
/// </summary>
public sealed partial class UnexpectedErrorDialogViewModel : DialogViewModel<bool>
{
    public UnexpectedErrorDialogViewModel(string? correlationId)
        : base(LocalizedText.Of("Error.Unexpected.Title"), DialogSize.Confirm)
    {
        CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : correlationId;
    }

    public LocalizedText Message { get; } = LocalizedText.Of("Error.Unexpected.Message");

    public LocalizedText ReferenceLabel { get; } = LocalizedText.Of("Error.Unexpected.CorrelationId.Label");

    /// <summary>The reference to show as an LTR run, or <see langword="null"/> when the error carried none.</summary>
    public string? CorrelationId { get; }

    public bool HasReference => CorrelationId is not null;

    [RelayCommand]
    private void Acknowledge() => Close(true);
}
