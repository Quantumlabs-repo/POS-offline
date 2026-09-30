using System.Collections.Concurrent;
using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Pipeline;

/// <summary>Limits <c>permission.denied</c> audit rows to one per user + permission per minute (SECURITY.md §7.1).</summary>
internal sealed class PermissionDenialThrottle(IClock clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly IClock _clock = clock;
    private readonly ConcurrentDictionary<(Guid? UserId, string Key), DateTimeOffset> _lastWritten = new();

    public bool ShouldAudit(Guid? userId, string key)
    {
        var now = _clock.UtcNow;
        var entry = (userId, key);
        while (true)
        {
            if (!_lastWritten.TryGetValue(entry, out var last))
            {
                if (_lastWritten.TryAdd(entry, now))
                {
                    return true;
                }

                continue;
            }

            if (now - last < Window)
            {
                return false;
            }

            if (_lastWritten.TryUpdate(entry, now, last))
            {
                return true;
            }
        }
    }
}
