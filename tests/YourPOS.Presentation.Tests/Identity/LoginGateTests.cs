using YourPOS.Application.Common;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class LoginGateTests : IDisposable
{
    private readonly IdentityHarness _h = new();

    private LoginGate Gate() => new(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, _h.Shell.Display);

    public void Dispose() => _h.Dispose();

    private static async Task TypeAndSignInAsync(GateViewModel gate)
    {
        var login = (LoginViewModel)gate;
        login.Username = "alice";
        login.Password = Secret("hunter2 hunter2");
        await login.SignInCommand.ExecuteAsync(null);
    }

    [Fact]
    public void TheGatesRunInTheDocumentedOrder()
    {
        Gate().Order.ShouldBe(StartupGateOrder.Login);
        new FirstRunGate(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, TestLog.For<FirstRunGate>()).Order.ShouldBe(StartupGateOrder.FirstRun);
        StartupGateOrder.FirstRun.ShouldBeLessThan(StartupGateOrder.Login);
    }

    [Fact]
    public async Task SignIn_ShowsOnlyTheLoginScreen()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login()));
        var host = new ScriptedGateHost().Then(TypeAndSignInAsync);

        await Gate().RunAsync(host, Ct);

        host.Shown.Single().ShouldBeOfType<LoginViewModel>();
    }

    [Fact]
    public async Task ATemporaryPassword_ForcesAChange_BeforeTheShellOpens()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(mustChange: true)));
        _h.Dispatcher.OnCommand<ChangeOwnPasswordCommand, Unit>(_ => Result.Success(Unit.Value));
        var host = new ScriptedGateHost()
            .Then(TypeAndSignInAsync)
            .Then(async gate =>
            {
                var forced = (ForcedPasswordChangeViewModel)gate;
                forced.Form.CurrentPassword = Secret("temporary violet meadow");
                forced.Form.NewPassword = Secret("my own long passphrase");
                forced.Form.ConfirmPassword = Secret("my own long passphrase");
                await forced.ChangeCommand.ExecuteAsync(null);
            });

        await Gate().RunAsync(host, Ct);

        host.Shown.Select(shown => shown.GetType()).ShouldBe([typeof(LoginViewModel), typeof(ForcedPasswordChangeViewModel)]);
        _h.Dispatcher.Commands.OfType<ChangeOwnPasswordCommand>().Single().NewPassword.Reveal().ShouldBe("my own long passphrase");
    }

    [Fact]
    public async Task TheIdleLock_IsArmedBeforeTheForcedPasswordChange()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(mustChange: true)));
        _h.Dispatcher.OnCommand<ChangeOwnPasswordCommand, Unit>(_ => Result.Success(Unit.Value));
        var idle = new RecordingIdle();
        var gate = new LoginGate(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, _h.Shell.Display, idle);
        var host = new ScriptedGateHost()
            .Then(TypeAndSignInAsync)
            .Then(forcedGate =>
            {
                idle.Armed.ShouldBe([10]); // already armed while the temporary-password screen is showing
                var forced = (ForcedPasswordChangeViewModel)forcedGate;
                forced.Form.CurrentPassword = Secret("temporary violet meadow");
                forced.Form.NewPassword = Secret("my own long passphrase");
                forced.Form.ConfirmPassword = Secret("my own long passphrase");
                return forced.ChangeCommand.ExecuteAsync(null);
            });

        await gate.RunAsync(host, Ct);

        idle.Armed.ShouldBe([10]);
    }

    private sealed class RecordingIdle : IIdleLockService
    {
        public List<int> Armed { get; } = [];

        public void Arm(int minutes) => Armed.Add(minutes);

        public void Disarm()
        {
        }
    }

    [Fact]
    public async Task SigningOutInsteadOfChangingTheTemporaryPassword_ReturnsToTheLoginScreen()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(mustChange: true)));
        _h.Dispatcher.OnCommand<LogoutCommand, Unit>(_ => Result.Success(Unit.Value));
        _h.Dispatcher.OnCommand<ChangeOwnPasswordCommand, Unit>(_ => Result.Success(Unit.Value));
        var host = new ScriptedGateHost()
            .Then(TypeAndSignInAsync)
            .Then(gate => ((ForcedPasswordChangeViewModel)gate).SignOutCommand.ExecuteAsync(null))
            .Then(gate => { ((LoginViewModel)gate).Username = "x"; return TypeAndSignInAsync(gate); })
            .Then(async gate =>
            {
                var forced = (ForcedPasswordChangeViewModel)gate;
                forced.Form.CurrentPassword = Secret("temporary violet meadow");
                forced.Form.NewPassword = Secret("my own long passphrase");
                forced.Form.ConfirmPassword = Secret("my own long passphrase");
                await forced.ChangeCommand.ExecuteAsync(null);
            });

        await Gate().RunAsync(host, Ct);

        host.Shown.Select(shown => shown.GetType()).ShouldBe(
            [typeof(LoginViewModel), typeof(ForcedPasswordChangeViewModel), typeof(LoginViewModel), typeof(ForcedPasswordChangeViewModel)]);
        _h.Dispatcher.Commands.OfType<LogoutCommand>().Count().ShouldBe(1);
    }
}
