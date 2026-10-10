using YourPOS.Application.Security;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class SessionCoordinatorTests : IDisposable
{
    private readonly IdentityHarness _h = new();
    private readonly ShellViewModel _shell;
    private readonly MainWindowViewModel _main;
    private readonly SessionCoordinator _coordinator;
    private readonly RecordingGate _reauth;

    public SessionCoordinatorTests()
    {
        _h.Shell.SignIn(PermissionCodes.ProductsView);
        _reauth = new RecordingGate(_h.Shell);
        _shell = _h.Shell.CreateShell();
        var startup = new StartupViewModel(
            _h.Dispatcher, _h.Shell.Display, _h.Shell.Localization, _h.Shell.License, [_reauth], new FakeAppLifetime(),
            _h.Shell.Ui, _h.Shell.Time, TestLog.For<StartupViewModel>());
        _main = new MainWindowViewModel(startup, _shell, _h.Shell.DialogHost, _h.Shell.Ui, TestLog.For<MainWindowViewModel>());
        var provider = new TestServiceProvider().Add(() => _main);
        _coordinator = new SessionCoordinator(
            provider, _h.Dispatcher, _h.Shell.Session, _h.Shell.Navigation, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, new NoGrants(), TestLog.For<SessionCoordinator>());
        _h.Dispatcher.OnCommand<LockSessionCommand, Unit>(_ =>
        {
            _h.Shell.Session.Lock();
            return Result.Success(Unit.Value);
        });
        _h.Dispatcher.OnCommand<LogoutCommand, Unit>(_ =>
        {
            _h.Shell.Session.EndSession();
            return Result.Success(Unit.Value);
        });
    }

    public void Dispose() => _h.Dispose();

    /// <summary>Stands for the login gate: counts runs and signs a (different) user in, as the real gate would.</summary>
    private sealed class RecordingGate(ShellHarness shell) : IStartupGate
    {
        public int Order => StartupGateOrder.Login;

        public int Runs { get; private set; }

        public Task RunAsync(IStartupGateHost host, CancellationToken ct)
        {
            Runs++;
            shell.SignIn(PermissionCodes.ProductsView);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Lock_ShowsTheUnlockScreenInPlaceOfTheShell_AndResumesAfterTheCorrectPassword()
    {
        _h.Dispatcher.OnCommand<UnlockSessionCommand, Unit>(_ =>
        {
            _h.Shell.Session.Unlock();
            return Result.Success(Unit.Value);
        });
        await _shell.EnterAsync(Ct);

        var locking = _coordinator.LockAsync(SessionLockReason.Manual, Ct);
        var unlock = _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>();
        _shell.IsActive.ShouldBeFalse(); // window shortcuts are dead while locked
        unlock.Username.ShouldBe("cashier");
        unlock.Password = Secret("hunter2 hunter2");
        await unlock.UnlockCommand.ExecuteAsync(null);
        await locking;

        _main.Root.ShouldBe(_shell);
        _shell.IsActive.ShouldBeTrue();
        _h.Shell.Session.IsLocked.ShouldBeFalse();
        _h.Dispatcher.Commands.OfType<LockSessionCommand>().Count().ShouldBe(1);
    }

    [Fact]
    public async Task Locking_CancelsOpenDialogs_SoNothingStaysVisibleOverTheLockScreen()
    {
        _h.Dispatcher.OnCommand<UnlockSessionCommand, Unit>(_ => Result.Success(Unit.Value));
        await _shell.EnterAsync(Ct);
        var dialog = _h.Shell.Dialogs.ConfirmAsync(new YourPOS.Presentation.Dialogs.ConfirmRequest(
            YourPOS.Presentation.Localization.LocalizedText.Of("a"), YourPOS.Presentation.Localization.LocalizedText.Of("b"),
            YourPOS.Presentation.Localization.LocalizedText.Of("c"), YourPOS.Presentation.Localization.LocalizedText.Of("d")), Ct);
        _h.Shell.DialogHost.IsDialogOpen.ShouldBeTrue();

        var locking = _coordinator.LockAsync(SessionLockReason.Idle, Ct);

        _h.Shell.DialogHost.IsDialogOpen.ShouldBeFalse();
        (await dialog).ShouldBeFalse();
        _h.Dispatcher.Commands.OfType<LockSessionCommand>().Single().Reason.ShouldBe(SessionLockReason.Idle);
        _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>().SwitchUserCommand.Execute(null);
        await locking;
    }

    [Fact]
    public async Task WhenTheLockCommandFails_TheTerminalIsLockedAnyway()
    {
        _h.Dispatcher.OnCommand<LockSessionCommand, Unit>(_ => Error.Create(ErrorCategory.DatabaseUnavailable, "Database.Unavailable"));
        await _shell.EnterAsync(Ct);

        var locking = _coordinator.LockAsync(SessionLockReason.Idle, Ct);

        _h.Shell.Session.IsLocked.ShouldBeTrue();
        _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>().SwitchUserCommand.Execute(null);
        await locking;
    }

    [Fact]
    public async Task APendingSignOutPrompt_DoesNotStopTheIdleLock()
    {
        await _shell.EnterAsync(Ct);
        _h.Dispatcher.OnCommand<UnlockSessionCommand, Unit>(_ => Result.Success(Unit.Value));
        ((CounterPage)_h.Shell.Navigation.Current!).Veto = true;
        var signOut = _coordinator.SignOutAsync(Ct);
        signOut.IsCompleted.ShouldBeTrue(); // vetoed immediately in the harness; the flag must be released

        var locking = _coordinator.LockAsync(SessionLockReason.Idle, Ct);

        _h.Shell.Session.IsLocked.ShouldBeTrue();
        _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>().SwitchUserCommand.Execute(null);
        await locking;
    }

    [Fact]
    public async Task AWrongUnlockPassword_KeepsTheScreenLocked()
    {
        _h.Dispatcher.OnCommand<UnlockSessionCommand, Unit>(_ => Error.Create(ErrorCategory.BusinessRule, "Identity.InvalidCredentials"));
        await _shell.EnterAsync(Ct);
        var locking = _coordinator.LockAsync(SessionLockReason.Manual, Ct);
        var unlock = _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>();
        unlock.Password = Secret("wrong");

        await unlock.UnlockCommand.ExecuteAsync(null);

        unlock.Error!.Key.ShouldBe("Error.Identity.InvalidCredentials");
        unlock.Password.ShouldBeNull();
        locking.IsCompleted.ShouldBeFalse();
        _h.Shell.Session.IsLocked.ShouldBeTrue();
        unlock.SwitchUserCommand.Execute(null);
        await locking;
    }

    [Fact]
    public async Task SwitchingUserFromTheLockScreen_EndsTheSession_AndRunsTheLoginGateAgain()
    {
        await _shell.EnterAsync(Ct);
        var locking = _coordinator.LockAsync(SessionLockReason.Manual, Ct);
        _main.Root.ShouldBeOfType<StartupViewModel>().CurrentGate.ShouldBeOfType<UnlockViewModel>().SwitchUserCommand.Execute(null);
        await locking;

        _reauth.Runs.ShouldBe(1);
        _h.Dispatcher.Commands.OfType<LogoutCommand>().Count().ShouldBe(1);
        _h.Shell.Session.IsLocked.ShouldBeFalse();
        _main.Root.ShouldBe(_shell); // the shell is entered again for the new session
    }

    [Fact]
    public async Task SignOut_ResetsTheNavigation_LogsOut_AndReturnsToTheSignInGate()
    {
        await _shell.EnterAsync(Ct);

        await _coordinator.SignOutAsync(Ct);

        _reauth.Runs.ShouldBe(1);
        _h.Dispatcher.Commands.OfType<LogoutCommand>().Count().ShouldBe(1);
        _main.Root.ShouldBe(_shell);
        _shell.IsActive.ShouldBeTrue();
        _h.Shell.Session.IsAuthenticated.ShouldBeTrue(); // the new session
    }

    [Fact]
    public async Task SignOut_IsRefused_WhenThePageVetoesLeaving()
    {
        await _shell.EnterAsync(Ct);
        ((CounterPage)_h.Shell.Navigation.Current!).Veto = true;

        await _coordinator.SignOutAsync(Ct);

        _h.Shell.Session.IsAuthenticated.ShouldBeTrue();
        _h.Dispatcher.Commands.OfType<LogoutCommand>().ShouldBeEmpty();
        _reauth.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task TheTopBarMenuCommands_AreEnabledOnlyWhileSignedIn_AndCallTheCoordinator()
    {
        var calls = new List<string>();
        var topBar = new TopBarViewModel(
            _h.Shell.Display, _h.Shell.Navigation, _h.Shell.License, new ShellHarness.NoShift(), _h.Shell.Session, _h.Shell.Localization,
            _h.Shell.Languages, _h.Shell.DialogHost, _h.Shell.Ui, _h.Shell.Time, new RecordingCoordinator(calls));

        topBar.LockCommand.CanExecute(null).ShouldBeTrue();
        await topBar.LockCommand.ExecuteAsync(null);
        await topBar.SignOutCommand.ExecuteAsync(null);
        await topBar.ChangePasswordCommand.ExecuteAsync(null);
        _h.Shell.Session.EndSession();

        calls.ShouldBe(["lock", "signout", "password"]);
        topBar.LockCommand.CanExecute(null).ShouldBeFalse();
    }

    private sealed class NoGrants : IOverrideGrantStore
    {
        public void Add(OverrideGrant grant)
        {
        }

        public bool TryPeek(Guid grantId, string permission, Guid requesterUserId, string requestName, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out OverrideGrant? grant)
        {
            grant = null;
            return false;
        }

        public bool TryConsume(Guid grantId, string permission, Guid requesterUserId, string requestName, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out OverrideGrant? grant)
        {
            grant = null;
            return false;
        }

        public void Clear()
        {
        }
    }

    private sealed class RecordingCoordinator(List<string> calls) : ISessionCoordinator
    {
        public Task LockAsync(SessionLockReason reason = SessionLockReason.Manual, CancellationToken ct = default) { calls.Add("lock"); return Task.CompletedTask; }

        public Task SignOutAsync(CancellationToken ct = default) { calls.Add("signout"); return Task.CompletedTask; }

        public Task ChangePasswordAsync(CancellationToken ct = default) { calls.Add("password"); return Task.CompletedTask; }
    }
}
