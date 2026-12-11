namespace YourPOS.Application.Identity.Policies;

/// <summary>
/// Progressive lockout (SECURITY.md §5.4): failures 1–4 cost only the hashing time; the 5th consecutive failure locks
/// the account for 1 minute, and every further failure (after the lock has expired) doubles it — 1, 2, 4, 8, then
/// 15 minutes at most. A lockout is always temporary. The same schedule applies to the global recovery-code counter
/// (§5.5). Attempts made while a lock is active are refused without verifying and without counting.
/// </summary>
public static class LockoutPolicy
{
    /// <summary>The consecutive failure that first locks the account.</summary>
    public const int FirstLockingFailure = 5;

    public static readonly TimeSpan FirstLockDuration = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan MaximumLockDuration = TimeSpan.FromMinutes(15);

    /// <summary>True when <paramref name="lockedUntil"/> is still in the future at <paramref name="now"/>.</summary>
    public static bool IsLocked(DateTimeOffset? lockedUntil, DateTimeOffset now) => lockedUntil is { } until && until > now;

    /// <summary>The lock duration after the <paramref name="failedCount"/>-th consecutive failure, or null (no lock).</summary>
    public static TimeSpan? LockDurationFor(int failedCount)
    {
        if (failedCount < FirstLockingFailure)
        {
            return null;
        }

        var doublings = failedCount - FirstLockingFailure;
        if (doublings >= 4)
        {
            return MaximumLockDuration;
        }

        var duration = FirstLockDuration * (1 << doublings);
        return duration < MaximumLockDuration ? duration : MaximumLockDuration;
    }

    /// <summary>When a lock that starts at <paramref name="now"/> after the <paramref name="failedCount"/>-th failure ends, or null.</summary>
    public static DateTimeOffset? LockedUntilAfter(int failedCount, DateTimeOffset now)
        => LockDurationFor(failedCount) is { } duration ? now + duration : null;
}
