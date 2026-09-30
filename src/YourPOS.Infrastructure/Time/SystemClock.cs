using YourPOS.Application.Abstractions;

namespace YourPOS.Infrastructure.Time;

/// <summary>The production <see cref="IClock"/> over <see cref="TimeProvider"/> (tests substitute FakeTimeProvider).</summary>
public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    public DateTimeOffset UtcNow => _timeProvider.GetUtcNow();
}
