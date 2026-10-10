using CommunityToolkit.Mvvm.Input;
using YourPOS.Application.Messaging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Identity;

/// <summary>The voluntary "Change my password" dialog (user menu). Result true = changed.</summary>
public sealed partial class ChangePasswordDialogViewModel(IDispatcher dispatcher, IErrorPresenter errors)
    : DialogViewModel<bool>(LocalizedText.Of("ChangePassword.Title"), DialogSize.Form)
{
    public PasswordChangeForm Form { get; } = new(dispatcher, errors);

    [RelayCommand]
    private async Task SubmitAsync()
    {
        IsBusy = true;
        try
        {
            if (await Form.SubmitAsync())
            {
                Close(true);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Dismiss() => Cancel();
}
