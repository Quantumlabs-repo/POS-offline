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

    /// <summary>
    /// Shows <paramref name="gate"/> full-window (the lock screen) in place of the shell and awaits its result. The shell and
    /// its current page stay alive; the shell's shortcuts are disabled meanwhile. Call <see cref="ResumeShell"/> afterwards.
    /// </summary>
    public Task<TResult?> ShowGateAsync<TResult>(GateViewModel<TResult> gate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gate);
        _shell.IsActive = false;
        Root = _startup;
        return _startup.ShowAsync(gate, ct);
    }

    /// <summary>Returns to the shell after <see cref="ShowGateAsync{TResult}"/> (for example after an unlock).</summary>
    public void ResumeShell()
    {
        Root = _shell;
        _shell.IsActive = true;
    }

    /// <summary>
    /// After the session ended (sign out, switch user): shows the gates from the sign-in step again, then enters the shell
    /// at its landing page for the new session.
    /// </summary>
    public Task ReauthenticateAsync(CancellationToken ct = default)
    {
        _shell.IsActive = false;
        Root = _startup;
        return _startup.RunGatesAsync(StartupGateOrder.Login, ct);
    }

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
