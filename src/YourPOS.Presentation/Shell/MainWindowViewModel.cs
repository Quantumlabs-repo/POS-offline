using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// The root ViewModel of the one main window (DESIGN-SYSTEM §8.1): <see cref="Root"/> is the
/// <see cref="StartupViewModel"/> while the startup sequence runs, then the <see cref="ShellViewModel"/>. The dialog
/// overlay (<see cref="DialogHost"/>) lives at window level so it covers the startup gates and the shell alike.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly StartupViewModel _startup;
    private readonly ShellViewModel _shell;
    private readonly IUiThread _ui;
    private readonly ILogger<MainWindowViewModel> _logger;

    public MainWindowViewModel(
        StartupViewModel startup,
        ShellViewModel shell,
        DialogHostViewModel dialogHost,
        IUiThread ui,
        ILogger<MainWindowViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(dialogHost);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(logger);
        _startup = startup;
        _shell = shell;
        DialogHost = dialogHost;
        _ui = ui;
        _logger = logger;
        _root = startup;
        _startup.Completed += OnStartupCompleted;
    }

    public DialogHostViewModel DialogHost { get; }

    /// <summary>The shell, for window-level key bindings (its commands are enabled only after startup completed).</summary>
    public ShellViewModel Shell => _shell;

    /// <summary>The startup sequence, then the shell.</summary>
    [ObservableProperty]
    private object _root;

    /// <summary>Runs the startup sequence; when it completes the shell replaces it and opens its landing page.</summary>
    public Task StartAsync(CancellationToken ct = default) => _startup.RunAsync(ct);

    private void OnStartupCompleted(object? sender, EventArgs e) => _ui.Post(() => _ = EnterShellAsync());

    private async Task EnterShellAsync()
    {
        try
        {
            Root = _shell;
            await _shell.EnterAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Opening the landing page failed.");
        }
    }
}
