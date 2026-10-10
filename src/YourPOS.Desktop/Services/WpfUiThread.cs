using System.Windows.Threading;
using YourPOS.Presentation.Threading;

namespace YourPOS.Desktop.Services;

/// <summary><see cref="IUiThread"/> over the WPF dispatcher of the application (P3-D2).</summary>
internal sealed class WpfUiThread : IUiThread
{
    private static Dispatcher Dispatcher => System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

    public bool CheckAccess() => Dispatcher.CheckAccess();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var dispatcher = Dispatcher;
        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
