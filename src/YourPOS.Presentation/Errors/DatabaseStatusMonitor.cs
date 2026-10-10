using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Application.Messaging;
using YourPOS.Application.Startup;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Status;

namespace YourPOS.Presentation.Errors;

/// <summary>
/// <see cref="IDatabaseStatus"/> fed by <see cref="ReportUnavailable"/> and by a re-check loop: while unavailable it
/// dispatches <see cref="CheckDatabaseHealthQuery"/> every <see cref="RecheckInterval"/> (5 s) through
/// <see cref="TimeProvider"/>; on a non-<c>Unavailable</c> answer it marks the database available again and posts the
/// "Database connection restored." Info message.
/// </summary>
public sealed partial class DatabaseStatusMonitor : IDatabaseStatus, IDisposable
{
    /// <summary>How often an unavailable database is re-checked (DESIGN-SYSTEM §8.6).</summary>
    public static readonly TimeSpan RecheckInterval = TimeSpan.FromSeconds(5);

    private readonly IDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly IStatusMessageService _status;
    private readonly ILogger<DatabaseStatusMonitor> _logger;
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private int _checking;
    private bool _available = true;

    public DatabaseStatusMonitor(
        IDispatcher dispatcher,
        TimeProvider time,
        IStatusMessageService status,
        ILogger<DatabaseStatusMonitor> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(logger);
        _dispatcher = dispatcher;
        _time = time;
        _status = status;
        _logger = logger;
    }

    public bool IsAvailable
    {
        get
        {
            lock (_gate)
            {
                return _available;
            }
        }
    }

    public event EventHandler? Changed;

    public void ReportUnavailable()
    {
        lock (_gate)
        {
            if (!_available)
            {
                return;
            }

            _available = false;
            _timer?.Dispose();
            _timer = _time.CreateTimer(_ => _ = RecheckAsync(), null, RecheckInterval, RecheckInterval);
        }

        LogUnavailable();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private async Task RecheckAsync()
    {
        // A slow check must not stack up behind the timer.
        if (Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return;
        }

        try
        {
            var result = await _dispatcher.QueryAsync(new CheckDatabaseHealthQuery());
            if (result.IsSuccess && result.Value.Status != DatabaseHealthStatus.Unavailable)
            {
                MarkAvailable();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRecheckFailed(exception);
        }
        finally
        {
            Interlocked.Exchange(ref _checking, 0);
        }
    }

    private void MarkAvailable()
    {
        lock (_gate)
        {
            if (_available)
            {
                return;
            }

            _available = true;
            _timer?.Dispose();
            _timer = null;
        }

        LogRestored();
        Changed?.Invoke(this, EventArgs.Empty);
        _status.Post(new StatusMessage(LocalizedText.Of("Status.Database.Restored"), StatusSeverity.Info));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The database became unavailable; re-checking every 5 seconds.")]
    private partial void LogUnavailable();

    [LoggerMessage(Level = LogLevel.Information, Message = "The database connection was restored.")]
    private partial void LogRestored();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The database re-check failed unexpectedly.")]
    private partial void LogRecheckFailed(Exception exception);
}
