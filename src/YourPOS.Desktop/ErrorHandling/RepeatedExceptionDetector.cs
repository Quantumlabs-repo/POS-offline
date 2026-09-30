namespace YourPOS.Desktop.ErrorHandling;

/// <summary>
/// Detects a crash loop on the UI thread (ARCHITECTURE §13.4): the same exception (type and message) seen
/// <see cref="Threshold"/> times within <see cref="Window"/> means the app should shut down gracefully instead of
/// showing the same dialog forever. Not thread-safe; called on the UI thread only.
/// </summary>
public sealed class RepeatedExceptionDetector
{
    public const int Threshold = 3;

    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _seen = new(StringComparer.Ordinal);

    public RepeatedExceptionDetector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <summary>Records one occurrence; returns <see langword="true"/> when the repeat threshold is reached.</summary>
    public bool RecordAndCheck(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var now = _timeProvider.GetUtcNow();
        var key = exception.GetType().FullName + "\n" + exception.Message;

        if (!_seen.TryGetValue(key, out var times))
        {
            times = new Queue<DateTimeOffset>();
            _seen[key] = times;
        }

        times.Enqueue(now);
        while (times.Count > 0 && now - times.Peek() > Window)
        {
            times.Dequeue();
        }

        // Forget other signatures that aged out so the map stays small.
        foreach (var stale in _seen.Where(p => p.Key != key && p.Value.Count > 0 && now - p.Value.Last() > Window)
                     .Select(p => p.Key).ToList())
        {
            _seen.Remove(stale);
        }

        return times.Count >= Threshold;
    }
}
