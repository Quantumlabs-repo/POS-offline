using System.ComponentModel;

namespace YourPOS.Presentation.Status;

/// <summary><see cref="IStatusMessageService"/> with <see cref="TimeProvider"/>-driven auto-clear.</summary>
public sealed class StatusMessageService : IStatusMessageService, IDisposable
{
    /// <summary>Auto-clear delay of Info/Success messages (DESIGN-SYSTEM §7.9).</summary>
    public static readonly TimeSpan DefaultTransientDuration = TimeSpan.FromSeconds(6);

    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (StatusMessage Message, long Sequence)> _conditions = new(StringComparer.Ordinal);
    private StatusMessage? _transient;
    private ITimer? _timer;
    private long _sequence;

    public StatusMessageService(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public StatusMessage? Current
    {
        get
        {
            lock (_gate)
            {
                return CurrentCore();
            }
        }
    }

    public bool IsAssertive => Current?.Severity == StatusSeverity.Error;

    public void Post(StatusMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_gate)
        {
            if (_transient is { Severity: >= StatusSeverity.Warning } persistent && message.Severity < persistent.Severity)
            {
                return;
            }

            _transient = message;
            _timer?.Dispose();
            _timer = null;
            if (message.Severity is StatusSeverity.Info or StatusSeverity.Success)
            {
                var delay = message.Duration ?? DefaultTransientDuration;
                var token = message;
                _timer = _time.CreateTimer(_ => Expire(token), null, delay, Timeout.InfiniteTimeSpan);
            }
        }

        RaiseChanged();
    }

    public void Dismiss()
    {
        lock (_gate)
        {
            if (_transient is null)
            {
                return;
            }

            _transient = null;
            _timer?.Dispose();
            _timer = null;
        }

        RaiseChanged();
    }

    public void SetCondition(string conditionKey, StatusMessage message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(conditionKey);
        ArgumentNullException.ThrowIfNull(message);
        lock (_gate)
        {
            _conditions[conditionKey] = (message, ++_sequence);
        }

        RaiseChanged();
    }

    public void ClearCondition(string conditionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(conditionKey);
        lock (_gate)
        {
            if (!_conditions.Remove(conditionKey))
            {
                return;
            }
        }

        RaiseChanged();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private void Expire(StatusMessage message)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_transient, message))
            {
                return;
            }

            _transient = null;
            _timer?.Dispose();
            _timer = null;
        }

        RaiseChanged();
    }

    private StatusMessage? CurrentCore()
    {
        if (_transient is not null)
        {
            return _transient;
        }

        return _conditions.Values
            .OrderByDescending(entry => entry.Message.Severity)
            .ThenByDescending(entry => entry.Sequence)
            .Select(entry => entry.Message)
            .FirstOrDefault();
    }

    private void RaiseChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Current)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAssertive)));
    }
}
