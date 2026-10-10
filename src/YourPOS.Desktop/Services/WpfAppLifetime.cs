using YourPOS.Presentation.Shell;

namespace YourPOS.Desktop.Services;

/// <summary><see cref="IAppLifetime"/> over <c>Application.Shutdown</c> (startup screens that end the process: "Close YourPOS").</summary>
internal sealed class WpfAppLifetime : IAppLifetime
{
    public void Shutdown(int exitCode)
    {
        var app = System.Windows.Application.Current;
        if (app is null)
        {
            return;
        }

        if (app.Dispatcher.CheckAccess())
        {
            app.Shutdown(exitCode);
        }
        else
        {
            app.Dispatcher.BeginInvoke(() => app.Shutdown(exitCode));
        }
    }
}
