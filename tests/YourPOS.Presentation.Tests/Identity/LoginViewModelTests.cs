using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Common;
using YourPOS.Presentation.Identity;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class LoginViewModelTests : IDisposable
{
    private readonly IdentityHarness _h = new();

    private LoginViewModel Create() => new(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, _h.Shell.Display);

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task EmptyFields_AreRejectedLocally_WithoutDispatching()
    {
        var vm = Create();

        await vm.SignInCommand.ExecuteAsync(null);

        vm.Error!.Key.ShouldBe("Login.Error.Required");
        _h.Dispatcher.Commands.ShouldBeEmpty();
        vm.Result.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task SuccessfulSignIn_CompletesTheGate_AppliesTheEffectiveLanguage_AndClearsThePassword()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(language: "ar")));
        var vm = Create();
        vm.Username = "  alice ";
        vm.Password = Secret("hunter2 hunter2");

        await vm.SignInCommand.ExecuteAsync(null);

        var result = await vm.Result.WaitAsync(Ct);
        result!.Username.ShouldBe("alice");
        _h.Shell.Localization.CurrentLanguage.ShouldBe("ar");
        vm.Password.ShouldBeNull();
        ((LoginCommand)_h.Dispatcher.Commands.Single()).Username.ShouldBe("alice");
    }

    [Fact]
    public async Task FailedSignIn_ShowsTheGenericMessage_ClearsThePassword_AndKeepsTheGateOpen()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Failure(IdentityErrorCodes.InvalidCredentials));
        var vm = Create();
        vm.Username = "alice";
        vm.Password = Secret("wrong");

        await vm.SignInCommand.ExecuteAsync(null);

        vm.Error!.Key.ShouldBe("Error." + IdentityErrorCodes.InvalidCredentials);
        vm.Password.ShouldBeNull();
        vm.Result.IsCompleted.ShouldBeFalse();
        vm.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public async Task ALanguageChosenOnTheLoginScreen_IsSavedAsThePreference_AndKept()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(language: "en")));
        _h.Dispatcher.OnCommand<ChangeOwnLanguageCommand, string>(command => Result.Success(command.Language!));
        var vm = Create();
        await vm.SetLanguageCommand.ExecuteAsync("ar");
        vm.Username = "alice";
        vm.Password = Secret("hunter2 hunter2");

        await vm.SignInCommand.ExecuteAsync(null);

        _h.Shell.Localization.CurrentLanguage.ShouldBe("ar");
        _h.Dispatcher.Commands.OfType<ChangeOwnLanguageCommand>().Single().Language.ShouldBe("ar");
    }

    [Fact]
    public async Task WithoutAnExplicitChoice_TheUsersPreferenceWins()
    {
        _h.Dispatcher.OnCommand<LoginCommand, LoginResult>(_ => Result.Success(Login(language: "ar")));
        var vm = Create();
        vm.Username = "alice";
        vm.Password = Secret("hunter2 hunter2");

        await vm.SignInCommand.ExecuteAsync(null);

        _h.Shell.Localization.CurrentLanguage.ShouldBe("ar");
        _h.Dispatcher.Commands.OfType<ChangeOwnLanguageCommand>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Recovery_RequiresMatchingPasswords_ThenShowsTheNewCodeOnce_AndNeedsTheSavedCheck()
    {
        _h.Dispatcher.OnCommand<RecoverOwnerPasswordCommand, OwnerPasswordRecovered>(
            _ => Result.Success(new OwnerPasswordRecovered(Guid.NewGuid(), Secret("NEWCO-DE123-45678-9ABCD"))));
        var vm = Create();
        vm.ShowRecoverCommand.Execute(null);
        vm.Username = "owner";
        vm.RecoveryCode = "AAAAA-BBBBB-CCCCC-DDDDD";
        vm.NewPassword = Secret("a brand new passphrase");
        vm.ConfirmPassword = Secret("something else entirely");

        await vm.RecoverCommand.ExecuteAsync(null);
        vm.ConfirmPasswordError!.Key.ShouldBe("Password.Confirm.Mismatch");
        _h.Dispatcher.Commands.ShouldBeEmpty();

        vm.NewPassword = Secret("a brand new passphrase");
        vm.ConfirmPassword = Secret("a brand new passphrase");
        await vm.RecoverCommand.ExecuteAsync(null);

        vm.Mode.ShouldBe(LoginMode.RecoveryCodeIssued);
        vm.IssuedRecoveryCode.ShouldBe("NEWCO-DE123-45678-9ABCD");
        vm.FinishRecoveryCommand.CanExecute(null).ShouldBeFalse();
        vm.HasSavedRecoveryCode = true;
        vm.FinishRecoveryCommand.Execute(null);
        vm.Mode.ShouldBe(LoginMode.SignIn);
        vm.IssuedRecoveryCode.ShouldBeNull();
        vm.Notice!.Key.ShouldBe("Login.Recover.Done");
    }

    [Fact]
    public async Task WrongRecoveryCode_ShowsTheGenericRecoveryError_AndKeepsTheForm()
    {
        _h.Dispatcher.OnCommand<RecoverOwnerPasswordCommand, OwnerPasswordRecovered>(_ => Failure(IdentityErrorCodes.RecoveryCodeInvalid));
        var vm = Create();
        vm.ShowRecoverCommand.Execute(null);
        vm.Username = "owner";
        vm.RecoveryCode = "AAAAA-BBBBB-CCCCC-DDDDD";
        vm.NewPassword = Secret("a brand new passphrase");
        vm.ConfirmPassword = Secret("a brand new passphrase");

        await vm.RecoverCommand.ExecuteAsync(null);

        vm.Mode.ShouldBe(LoginMode.Recover);
        vm.Error!.Key.ShouldBe("Error." + IdentityErrorCodes.RecoveryCodeInvalid);
        vm.NewPassword.ShouldBeNull();
    }
}
