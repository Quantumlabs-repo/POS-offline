using Microsoft.Extensions.Logging;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Security;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Identity;

/// <summary>Keyboard, mouse and scanner activity of the signed-in user (Desktop implements it over the WPF input manager).</summary>
public interface IUserActivityMonitor
{
    /// <summary>Raised on any user input. May fire on any thread; handlers must be cheap.</summary>
    event EventHandler? Activity;
}

internal sealed class NoUserActivityMonitor : IUserActivityMonitor
{
    public event EventHandler? Activity
    {
        add { }
        remove { }
    }
}

/// <summary>Arms and disarms the idle auto-lock (SECURITY.md §6.2).</summary>
public interface IIdleLockService
{
    /// <summary>Starts counting idle time for the current session; <paramref name="minutes"/> is the store's idle-lock setting (1 to 60).</summary>
    void Arm(int minutes);

    void Disarm();
}

/// <summary>
/// Locks the session after the configured idle time (SECURITY.md §6.2). Idle time is measured with the monotonic timestamp
/// (<see cref="TimeProvider.GetTimestamp"/>), so changing the wall clock neither triggers nor defers the lock. Armed by the
/// login gate; disarmed when the session ends. Only a session that is signed in and not already locked is locked.
/// </summary>
public sealed partial class IdleLockService : IIdleLockService, IDisposable
{
    /// <summary>How often the idle time is checked.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _time;
    private readonly IUserActivityMonitor _activity;
    private readonly UserSessionContext _session;
    private readonly ISessionCoordinator _coordinator;
    private readonly IUiThread _ui;
    private readonly ILogger<IdleLockService> _logger;
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private TimeSpan _idleLimit;
    private long _lastActivity;

    public IdleLockService(
        TimeProvider time,
        IUserActivityMonitor activity,
        UserSessionContext session,
        ISessionCoordinator coordinator,
        IUiThread ui,
        ILogger<IdleLockService> logger)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(logger);
        _time = time;
        _activity = activity;
        _session = session;
        _coordinator = coordinator;
        _ui = ui;
        _logger = logger;
        _activity.Activity += OnActivity;
        _session.SessionChanged += OnSessionChanged;
    }

    public bool IsArmed
    {
        get
        {
            lock (_gate)
            {
                return _timer is not null;
            }
        }
    }

    public void Arm(int minutes)
    {
        var limit = TimeSpan.FromMinutes(Math.Clamp(minutes, 1, 60));
        lock (_gate)
        {
            _timer?.Dispose();
            _idleLimit = limit;
            _lastActivity = _time.GetTimestamp();
            _timer = _time.CreateTimer(_ => Check(), null, CheckInterval, CheckInterval);
        }
    }

    public void Disarm()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose()
    {
        _activity.Activity -= OnActivity;
        _session.SessionChanged -= OnSessionChanged;
        Disarm();
    }

    private void OnActivity(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            _lastActivity = _time.GetTimestamp();
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        if (_session.Session is null)
        {
            Disarm();
        }
        else if (!_session.IsLocked)
        {
            OnActivity(sender, e);
        }
    }

    private void Check()
    {
        bool expired;
        lock (_gate)
        {
            expired = _timer is not null && _time.GetElapsedTime(_lastActivity) >= _idleLimit;
        }

        if (!expired || !_session.IsAuthenticated || _session.IsLocked)
        {
            return;
        }

        _ui.Post(() => _ = LockAsync());
    }

    private async Task LockAsync()
    {
        try
        {
            await _coordinator.LockAsync(SessionLockReason.Idle);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLockFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The idle lock failed.")]
    private partial void LogLockFailed(Exception exception);
}
