using YourPOS.Application.Authorization;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class IdleLockServiceTests : IDisposable
{
    private readonly ShellHarness _h = new();
    private readonly ManualActivity _activity = new();
    private readonly List<SessionLockReason> _locks = [];
    private readonly IdleLockService _service;

    public IdleLockServiceTests()
    {
        _h.Session.BeginSession(new UserSession(Guid.NewGuid(), Guid.NewGuid(), "alice", new HashSet<string>([PermissionCodes.SalesCreate])) { RoleId = SystemRoles.CashierId });
        _service = new IdleLockService(_h.Time, _activity, _h.Session, new Coordinator(_locks, _h.Session), _h.Ui, TestLog.For<IdleLockService>());
    }

    public void Dispose()
    {
        _service.Dispose();
        _h.Dispose();
    }

    private sealed class ManualActivity : IUserActivityMonitor
    {
        public event EventHandler? Activity;

        public void Touch() => Activity?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Coordinator(List<SessionLockReason> locks, UserSessionContext session) : ISessionCoordinator
    {
        public Task LockAsync(SessionLockReason reason = SessionLockReason.Manual, CancellationToken ct = default)
        {
            locks.Add(reason);
            session.Lock();
            return Task.CompletedTask;
        }

        public Task SignOutAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task ChangePasswordAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public void LocksAfterTheConfiguredIdleTime_Once()
    {
        _service.Arm(5);

        _h.Time.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(50));
        _locks.ShouldBeEmpty();
        _h.Time.Advance(TimeSpan.FromSeconds(20));
        _locks.ShouldBe([SessionLockReason.Idle]);

        _h.Time.Advance(TimeSpan.FromMinutes(10));
        _locks.Count.ShouldBe(1); // already locked: not locked again
    }

    [Fact]
    public void InputRestartsTheCountdown()
    {
        _service.Arm(5);
        _h.Time.Advance(TimeSpan.FromMinutes(4));

        _activity.Touch();
        _h.Time.Advance(TimeSpan.FromMinutes(4));
        _locks.ShouldBeEmpty();
        _h.Time.Advance(TimeSpan.FromMinutes(2));

        _locks.ShouldBe([SessionLockReason.Idle]);
    }

    [Fact]
    public void ANotArmedService_NeverLocks_AndEndingTheSessionDisarms()
    {
        _h.Time.Advance(TimeSpan.FromHours(2));
        _locks.ShouldBeEmpty();

        _service.Arm(1);
        _h.Session.EndSession();
        _service.IsArmed.ShouldBeFalse();
        _h.Time.Advance(TimeSpan.FromHours(2));

        _locks.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 60)]
    public void TheConfiguredMinutes_AreClampedToTheDocumentedRange(int configured, int effective)
    {
        _service.Arm(configured);

        _h.Time.Advance(TimeSpan.FromMinutes(effective) - TimeSpan.FromSeconds(11));
        _locks.ShouldBeEmpty();
        _h.Time.Advance(TimeSpan.FromSeconds(11));
        _locks.ShouldBe([SessionLockReason.Idle]);
    }
}
