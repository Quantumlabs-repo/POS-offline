using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using YourPOS.Presentation.Errors;

namespace YourPOS.Desktop.ErrorHandling;

/// <summary>
/// Last-resort handlers (ARCHITECTURE §13.4). Expected failures never get here: they are <c>Result</c> errors, and
/// infrastructure exceptions are translated once in <c>CorrelationBehavior</c>.
/// <list type="bullet">
/// <item><b>Dispatcher</b>: log Error, show the Unexpected notice with a reference id, mark handled so the app stays
/// alive; the same exception 3 times within 10 s shuts the app down gracefully.</item>
/// <item><b>AppDomain</b>: log Fatal, flush logs, exit.</item>
/// <item><b>TaskScheduler.UnobservedTaskException</b>: log Error and mark observed.</item>
/// </list>
/// Transactions commit as their last step, so an unhandled exception can never leave partial financial data.
/// </summary>
public sealed class GlobalExceptionHandler
{
    /// <summary>Exit code when the app shuts down after a repeated UI exception or an AppDomain exception.</summary>
    public const int CrashExitCode = 1;

    /// <summary>
    /// Key under which the pipeline may attach its correlation id to an exception's <see cref="Exception.Data"/>;
    /// when absent a new reference id is generated and logged with the exception.
    /// </summary>
    public const string CorrelationIdDataKey = "CorrelationId";

    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly ErrorNoticePresenter _presenter;
    private readonly RepeatedExceptionDetector _detector;

    private System.Windows.Application? _app;
    private Action? _flushLogs;
    private bool _presenting;
    private bool _shuttingDown;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger, ErrorNoticePresenter presenter, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(presenter);
        _logger = logger;
        _presenter = presenter;
        _detector = new RepeatedExceptionDetector(timeProvider);
    }

    /// <param name="app">The WPF application.</param>
    /// <param name="flushLogs">Stops/disposes the host and flushes log sinks; called before a forced process exit.</param>
    public void Register(System.Windows.Application app, Action flushLogs)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(flushLogs);
        _app = app;
        _flushLogs = flushLogs;
        app.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    public void Unregister()
    {
        if (_app is not null)
        {
            _app.DispatcherUnhandledException -= OnDispatcherUnhandledException;
        }

        AppDomain.CurrentDomain.UnhandledException -= OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        _app = null;
    }

    /// <summary>Returns the pipeline correlation id attached to the exception chain, or a new short reference id.</summary>
    public static string ResolveCorrelationId(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Data[CorrelationIdDataKey] is string id && !string.IsNullOrWhiteSpace(id))
            {
                return id;
            }
        }

        return NewReferenceId();
    }

    /// <summary>A short, readable support reference (12 hex characters).</summary>
    public static string NewReferenceId() => Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (_shuttingDown)
        {
            return;
        }

        var correlationId = ResolveCorrelationId(e.Exception);
        _logger.LogError(e.Exception, "Unhandled UI exception {CorrelationId}", correlationId);

        if (_detector.RecordAndCheck(e.Exception))
        {
            _shuttingDown = true;
            _logger.LogCritical(
                "The same UI exception occurred {Count} times within {Window}; shutting down {CorrelationId}",
                RepeatedExceptionDetector.Threshold,
                RepeatedExceptionDetector.Window,
                correlationId);
            ShowSafely(ErrorNoticeViewModel.RepeatedUnexpected(correlationId));
            _app?.Shutdown(CrashExitCode);
            return;
        }

        if (_presenting)
        {
            // An exception raised while the notice is open is logged only; no stacked dialogs.
            return;
        }

        ShowSafely(ErrorNoticeViewModel.Unexpected(correlationId));
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        var correlationId = exception is null ? NewReferenceId() : ResolveCorrelationId(exception);
        _logger.LogCritical(
            exception,
            "Unhandled exception on a non-UI thread; the process will exit {CorrelationId} (terminating: {IsTerminating})",
            correlationId,
            e.IsTerminating);

        try
        {
            _flushLogs?.Invoke();
        }
#pragma warning disable CA1031 // The process is exiting; a failing flush must not mask the original exception.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        Environment.Exit(CrashExitCode);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "Unobserved task exception {CorrelationId}", ResolveCorrelationId(e.Exception));
        e.SetObserved();
    }

    private void ShowSafely(ErrorNoticeViewModel notice)
    {
        _presenting = true;
        try
        {
            _presenter.Show(notice);
        }
#pragma warning disable CA1031 // Showing the notice must never throw back into the dispatcher's unhandled path.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.LogError(ex, "Could not show the error notice");
        }
        finally
        {
            _presenting = false;
        }
    }
}
