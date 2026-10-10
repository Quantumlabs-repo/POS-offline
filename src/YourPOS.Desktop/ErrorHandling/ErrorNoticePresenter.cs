using System.Windows;
using YourPOS.Presentation.Errors;

namespace YourPOS.Desktop.ErrorHandling;

/// <summary>
/// Shows <see cref="ErrorNoticeWindow"/> modally on the UI thread. Used by <see cref="GlobalExceptionHandler"/> and the
/// startup failure path only; ViewModels never show windows directly (they use IDialogService from Phase 3).
/// </summary>
public sealed class ErrorNoticePresenter
{
    public void Show(ErrorNoticeViewModel notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var app = System.Windows.Application.Current;
        if (app is null)
        {
            return;
        }

        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.Invoke(() => Show(notice));
            return;
        }

        var window = new ErrorNoticeWindow(notice);
        var owner = app.MainWindow;
        if (owner is not null && owner.IsVisible && !ReferenceEquals(owner, window))
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        window.ShowDialog();
    }
}
