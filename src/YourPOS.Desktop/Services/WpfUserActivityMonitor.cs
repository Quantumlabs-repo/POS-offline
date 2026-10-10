using System.Windows.Input;
using YourPOS.Presentation.Identity;

namespace YourPOS.Desktop.Services;

/// <summary>
/// Reports any keyboard, mouse or stylus input of the application to the idle lock (SECURITY.md §6.2). Barcode scanners
/// type as keyboard input, so scanning keeps the session alive. [Win]: verify it fires on every kind of input and is cheap.
/// </summary>
internal sealed class WpfUserActivityMonitor : IUserActivityMonitor, IDisposable
{
    public WpfUserActivityMonitor() => InputManager.Current.PreProcessInput += OnPreProcessInput;

    public event EventHandler? Activity;

    public void Dispose() => InputManager.Current.PreProcessInput -= OnPreProcessInput;

    private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is KeyboardEventArgs or MouseEventArgs or TouchEventArgs or StylusEventArgs)
        {
            Activity?.Invoke(this, EventArgs.Empty);
        }
    }
}
