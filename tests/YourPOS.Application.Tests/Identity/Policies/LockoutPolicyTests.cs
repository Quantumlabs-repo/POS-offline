using YourPOS.Application.Identity.Policies;

namespace YourPOS.Application.Tests.Identity.Policies;

public sealed class LockoutPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Failures_before_the_fifth_do_not_lock(int failedCount)
    {
        LockoutPolicy.LockDurationFor(failedCount).ShouldBeNull();
        LockoutPolicy.LockedUntilAfter(failedCount, Now).ShouldBeNull();
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(7, 4)]
    [InlineData(8, 8)]
    [InlineData(9, 15)]
    [InlineData(10, 15)]
    [InlineData(31, 15)]
    [InlineData(32, 15)]
    [InlineData(1_000, 15)]
    [InlineData(int.MaxValue, 15)]
    public void Lock_doubles_from_one_minute_up_to_a_fifteen_minute_cap(int failedCount, int expectedMinutes)
    {
        LockoutPolicy.LockDurationFor(failedCount).ShouldBe(TimeSpan.FromMinutes(expectedMinutes));
        LockoutPolicy.LockedUntilAfter(failedCount, Now).ShouldBe(Now.AddMinutes(expectedMinutes));
    }

    [Fact]
    public void Constants_match_the_documented_schedule()
    {
        LockoutPolicy.FirstLockingFailure.ShouldBe(5);
        LockoutPolicy.FirstLockDuration.ShouldBe(TimeSpan.FromMinutes(1));
        LockoutPolicy.MaximumLockDuration.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Fact]
    public void No_lock_recorded_is_not_locked()
        => LockoutPolicy.IsLocked(null, Now).ShouldBeFalse();

    [Fact]
    public void A_lock_ending_in_the_future_is_active()
    {
        LockoutPolicy.IsLocked(Now.AddTicks(1), Now).ShouldBeTrue();
        LockoutPolicy.IsLocked(Now.AddMinutes(15), Now).ShouldBeTrue();
    }

    [Fact]
    public void A_lock_ending_exactly_now_or_earlier_has_expired()
    {
        LockoutPolicy.IsLocked(Now, Now).ShouldBeFalse();
        LockoutPolicy.IsLocked(Now.AddTicks(-1), Now).ShouldBeFalse();
        LockoutPolicy.IsLocked(Now.AddDays(-1), Now).ShouldBeFalse();
    }

    [Fact]
    public void Lock_boundary_is_offset_independent()
    {
        var lockedUntil = LockoutPolicy.LockedUntilAfter(5, Now)!.Value;
        var sameInstantElsewhere = lockedUntil.ToOffset(TimeSpan.FromHours(3));

        LockoutPolicy.IsLocked(lockedUntil, sameInstantElsewhere).ShouldBeFalse();
        LockoutPolicy.IsLocked(lockedUntil, sameInstantElsewhere.AddTicks(-1)).ShouldBeTrue();
    }
}
