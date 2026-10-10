using CommunityToolkit.Mvvm.Input;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Dialogs;

/// <summary>
/// Confirm/cancel dialog. For <see cref="ConfirmKind.Destructive"/> requests <see cref="DefaultIsSafe"/> is true: initial
/// focus is on the cancel (safe) button and Enter and Esc both cancel; confirming needs a click, Space on the focused
/// button or its access key (DESIGN-SYSTEM §7.8).
/// </summary>
public sealed partial class ConfirmDialogViewModel : DialogViewModel<bool>
{
    public ConfirmDialogViewModel(ConfirmRequest request)
        : base(Require(request).Title, DialogSize.Confirm)
    {
        Message = request.Message;
        ConfirmLabel = request.ConfirmLabel;
        CancelLabel = request.CancelLabel;
        Kind = request.Kind;
    }

    public LocalizedText Message { get; }

    public LocalizedText ConfirmLabel { get; }

    public LocalizedText CancelLabel { get; }

    public ConfirmKind Kind { get; }

    public bool IsDestructive => Kind == ConfirmKind.Destructive;

    public override bool DefaultIsSafe => IsDestructive;

    [RelayCommand]
    private void Confirm() => Close(true);

    [RelayCommand]
    private void Decline() => Close(false);

    private static ConfirmRequest Require(ConfirmRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request;
    }
}
