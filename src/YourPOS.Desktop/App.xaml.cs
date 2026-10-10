using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using YourPOS.Desktop.ErrorHandling;
using YourPOS.Desktop.Localization;
using YourPOS.Desktop.Services;
using YourPOS.Desktop.Shell;
using YourPOS.Presentation.Errors;
using YourPOS.Presentation.Formatting;
using YourPOS.Presentation.Localization;

namespace YourPOS.Desktop;

/// <summary>
/// Host lifetime (ARCHITECTURE §11.1): build the host (config → logging → Application → Infrastructure → Desktop),
/// start it (options <c>ValidateOnStart</c> runs here), show the one main window and run the startup sequence in it (splash,
/// database check, display settings, license read, then the Phase 4 gates: first run and login) before the shell opens.
/// </summary>
public partial class App : System.Windows.Application
{
    /// <summary>Exit code for an invalid configuration at startup.</summary>
    public const int ConfigurationErrorExitCode = 2;

    /// <summary>Exit code for any other startup failure.</summary>
    public const int StartupFailureExitCode = 3;

    private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

    private IHost? _host;
    private GlobalExceptionHandler? _exceptionHandler;
    private ThemeWiring? _themeWiring;
    private int _flushed;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _host = CompositionRoot.BuildHost(e.Args);
        }
#pragma warning disable CA1031 // Any build failure is reported to the user and logged, then the app exits non-zero.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            HandleStartupFailure(ex);
            return;
        }

        var services = _host.Services;
        LocalizationSource.Initialize(services.GetRequiredService<ILocalizationService>());
        _exceptionHandler = services.GetRequiredService<GlobalExceptionHandler>();
        _exceptionHandler.Register(this, FlushLogs);

        try
        {
            await _host.StartAsync();

            _themeWiring = new ThemeWiring(
                services.GetRequiredService<ILocalizationService>(),
                services.GetRequiredService<IDisplaySettings>(),
                Resources);
            var window = services.GetRequiredService<MainWindow>();
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();

            // The startup sequence runs inside the window; it returns when the shell has opened or startup stopped at a
            // blocking screen (database unavailable is a retry loop and does not return until it recovers).
            await services.GetRequiredService<YourPOS.Presentation.Shell.MainWindowViewModel>().StartAsync();
        }
#pragma warning disable CA1031 // See above: e.g. OptionsValidationException from ValidateOnStart, or a shell load failure.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            HandleStartupFailure(ex);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exceptionHandler?.Unregister();
        _themeWiring?.Dispose();
        FlushLogs();
        base.OnExit(e);
    }

    /// <summary>Stops and disposes the host (disposing the logger providers flushes Serilog). Idempotent.</summary>
    private void FlushLogs()
    {
        if (Interlocked.Exchange(ref _flushed, 1) == 1)
        {
            return;
        }

        var host = _host;
        if (host is not null)
        {
            try
            {
                // Off the UI thread so a hosted service's continuation can never deadlock on the dispatcher.
                Task.Run(() => host.StopAsync(CancellationToken.None)).Wait(_stopTimeout);
            }
#pragma warning disable CA1031 // Shutdown must complete even if a hosted service fails to stop.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Trace.TraceError("Host stop failed: {0}", ex.GetType().FullName);
            }

            host.Dispose();
        }

        Serilog.Log.CloseAndFlush();
    }

    private void HandleStartupFailure(Exception exception)
    {
        var services = _host?.Services;
        var logger = services?.GetService<ILoggerFactory>()?.CreateLogger("YourPOS.Startup");

        var localization = services?.GetService<ILocalizationService>()
            ?? new LocalizationService(new ResxStringTable(), NullLogger<LocalizationService>.Instance);
        LocalizationSource.Initialize(localization);

        ErrorNoticeViewModel notice;
        int exitCode;
        var invalidSetting = DescribeConfigurationFailure(exception);
        if (invalidSetting is not null)
        {
            Log(logger, exception, "Startup failed: invalid configuration ({Setting})", invalidSetting);
            notice = ErrorNoticeViewModel.ConfigurationError(invalidSetting);
            exitCode = ConfigurationErrorExitCode;
        }
        else
        {
            var reference = GlobalExceptionHandler.ResolveCorrelationId(exception);
            Log(logger, exception, "Startup failed {CorrelationId}", reference);
            notice = ErrorNoticeViewModel.StartupFailed(reference);
            exitCode = StartupFailureExitCode;
        }

        try
        {
            new ErrorNoticePresenter().Show(notice);
        }
        finally
        {
            FlushLogs();
            Shutdown(exitCode);
        }
    }

    /// <summary>
    /// Returns the invalid setting(s) for configuration failures (ARCHITECTURE §12: the error screen names the bad key),
    /// or <see langword="null"/> when the failure is not a configuration problem. Options validation messages name the
    /// options type and member; file-level failures (malformed JSON) name the file. No stack traces are shown.
    /// </summary>
    private static string? DescribeConfigurationFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case OptionsValidationException options:
                    var failures = options.Failures.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
                    return failures.Count > 0
                        ? string.Join(Environment.NewLine, failures)
                        : options.OptionsType.Name;
                case InvalidDataException data:
                    return data.Message;
            }
        }

        return null;
    }

    private static void Log(ILogger? logger, Exception exception, string template, string value)
    {
        if (logger is not null)
        {
#pragma warning disable CA2254 // Templates are the constants passed by HandleStartupFailure.
            logger.LogCritical(exception, template, value);
#pragma warning restore CA2254
        }
        else
        {
            // The host (and its logging) was never built: fall back to Serilog's static logger if configured.
            Serilog.Log.Fatal(exception, template, value);
        }
    }
}
