using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class FirstRunTests : IDisposable
{
    private static readonly IReadOnlyList<TimeZoneOption> Zones = [new("Asia/Beirut", "Beirut"), new("UTC", "UTC")];

    private readonly IdentityHarness _h = new();

    public void Dispose() => _h.Dispose();

    private FirstRunWizardViewModel Wizard() => new(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, Zones, "Asia/Beirut");

    private FirstRunGate Gate() => new(_h.Dispatcher, _h.Errors, _h.Shell.Localization, _h.Shell.Languages, TestLog.For<FirstRunGate>());

    private static void FillOwner(FirstRunWizardViewModel wizard)
    {
        wizard.Username = "owner";
        wizard.DisplayName = "The Owner";
        wizard.Password = Secret("a long enough passphrase");
        wizard.ConfirmPassword = Secret("a long enough passphrase");
    }

    [Fact]
    public async Task TheGate_ShowsTheWizard_OnlyWhileNoUserExists()
    {
        _h.Dispatcher.OnQuery<GetSignInContextQuery, SignInContext>(_ => Result.Success(new SignInContext(false, "en", "Shop")));
        var skipped = new ScriptedGateHost();
        await Gate().RunAsync(skipped, Ct);
        skipped.Shown.ShouldBeEmpty();

        _h.Dispatcher.OnQuery<GetSignInContextQuery, SignInContext>(_ => Result.Success(new SignInContext(true, "en", "")));
        var shown = new ScriptedGateHost().Then(gate =>
        {
            gate.ShouldBeOfType<FirstRunWizardViewModel>();
            ((FirstRunWizardViewModel)gate).Step = FirstRunStep.RecoveryCode;
            ((FirstRunWizardViewModel)gate).HasSavedRecoveryCode = true;
            ((FirstRunWizardViewModel)gate).FinishCommand.Execute(null);
            return Task.CompletedTask;
        });

        await Gate().RunAsync(shown, Ct);

        shown.Shown.Single().ShouldBeOfType<FirstRunWizardViewModel>();
    }

    [Fact]
    public async Task AFailingContextQuery_SkipsTheWizard()
    {
        _h.Dispatcher.OnQuery<GetSignInContextQuery, SignInContext>(_ => Result.Failure<SignInContext>(Failure("Database.Unavailable", ErrorCategory.DatabaseUnavailable)));
        var host = new ScriptedGateHost();

        await Gate().RunAsync(host, Ct);

        host.Shown.ShouldBeEmpty();
    }

    [Fact]
    public void Steps_AreValidatedBeforeAdvancing_AndBackReturns()
    {
        var wizard = Wizard();

        wizard.NextCommand.Execute(null);
        wizard.Step.ShouldBe(FirstRunStep.Store);
        wizard.StoreNameError!.Key.ShouldBe("FirstRun.Store.Name.Required");

        wizard.StoreName = "Corner Shop";
        wizard.NextCommand.Execute(null);
        wizard.Step.ShouldBe(FirstRunStep.Currency);
        wizard.StepLabel.Key.ShouldBe("FirstRun.Step");

        wizard.CurrencyCode = "US";
        wizard.NextCommand.Execute(null);
        wizard.CurrencyError.ShouldNotBeNull();
        wizard.Step.ShouldBe(FirstRunStep.Currency);

        wizard.CurrencyCode = "USD";
        wizard.NextCommand.Execute(null);
        wizard.Step.ShouldBe(FirstRunStep.Owner);
        wizard.BackCommand.Execute(null);
        wizard.Step.ShouldBe(FirstRunStep.Currency);
    }

    [Fact]
    public async Task Create_SendsTheWholeSetup_ThenShowsTheRecoveryCodeOnce_AndFinishNeedsTheSavedCheck()
    {
        _h.Dispatcher.OnCommand<CreateInitialOwnerCommand, InitialOwnerCreated>(
            _ => Result.Success(new InitialOwnerCreated(Guid.NewGuid(), Secret("ABCDE-FGHJK-MNPQR-STVWX"))));
        var wizard = Wizard();
        wizard.StoreName = "  Corner Shop ";
        wizard.SelectedPreset = CurrencyPreset.All[2];
        wizard.Step = FirstRunStep.Owner;
        FillOwner(wizard);

        await wizard.CreateCommand.ExecuteAsync(null);

        var command = _h.Dispatcher.Commands.OfType<CreateInitialOwnerCommand>().Single();
        command.Setup.Store.Name.ShouldBe("Corner Shop");
        command.Setup.Store.TimeZone.ShouldBe("Asia/Beirut");
        command.Setup.Currency.Code.ShouldBe("LBP");
        command.Setup.Currency.SymbolPosition.ShouldBe(CurrencySymbolPosition.Suffix);
        command.Setup.Currency.MinorUnits.ShouldBe(0);
        command.Setup.Currency.CashDenominations.ShouldBe([1000m, 5000m, 10000m, 20000m, 50000m, 100000m]);
        command.Username.ShouldBe("owner");
        wizard.Step.ShouldBe(FirstRunStep.RecoveryCode);
        wizard.RecoveryCode.ShouldBe("ABCDE-FGHJK-MNPQR-STVWX");
        wizard.Password.ShouldBeNull();
        wizard.FinishCommand.CanExecute(null).ShouldBeFalse();
        wizard.HasSavedRecoveryCode = true;
        wizard.FinishCommand.Execute(null);

        (await wizard.Result.WaitAsync(Ct)).ShouldBeTrue();
        wizard.RecoveryCode.ShouldBeNull();
    }

    [Fact]
    public async Task PasswordsThatDoNotMatch_NeverReachTheServer()
    {
        var wizard = Wizard();
        wizard.StoreName = "Shop";
        wizard.Step = FirstRunStep.Owner;
        FillOwner(wizard);
        wizard.ConfirmPassword = Secret("different");

        await wizard.CreateCommand.ExecuteAsync(null);

        wizard.ConfirmPasswordError!.Key.ShouldBe("Password.Confirm.Mismatch");
        _h.Dispatcher.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task ServerFieldErrors_ReturnToTheStepThatOwnsThem()
    {
        _h.Dispatcher.OnCommand<CreateInitialOwnerCommand, InitialOwnerCreated>(_ => Error.Validation(
            new Dictionary<string, string[]> { ["Setup.Currency.Symbol"] = [IdentityErrorCodes.InvalidStoreSetup] }));
        var wizard = Wizard();
        wizard.StoreName = "Shop";
        wizard.Step = FirstRunStep.Owner;
        FillOwner(wizard);

        await wizard.CreateCommand.ExecuteAsync(null);

        wizard.Step.ShouldBe(FirstRunStep.Currency);
        wizard.CurrencyError!.Key.ShouldBe("Error." + IdentityErrorCodes.InvalidStoreSetup);
    }

    [Theory]
    [InlineData("1, 5, 10", new[] { 1.0, 5.0, 10.0 })]
    [InlineData("0.5 1 2", new[] { 0.5, 1.0, 2.0 })]
    public void Denominations_ParseAscendingPositiveValues(string text, double[] expected)
        => FirstRunWizardViewModel.ParseDenominations(text)!.Select(value => (double)value).ShouldBe(expected);

    [Theory]
    [InlineData("5, 1")]
    [InlineData("1, 1")]
    [InlineData("0, 1")]
    [InlineData("a, b")]
    [InlineData("")]
    public void Denominations_RejectUnorderedOrInvalidLists(string text)
        => FirstRunWizardViewModel.ParseDenominations(text).ShouldBeNull();

    [Fact]
    public void ThePresetsAreConvenienceOnly_EverythingStaysEditable()
    {
        var wizard = Wizard();

        wizard.SelectedPreset = CurrencyPreset.All.Single(preset => preset.Code == "EUR");
        wizard.CurrencySymbol = "E";

        wizard.CurrencyCode.ShouldBe("EUR");
        wizard.CurrencySymbol.ShouldBe("E");
    }
}
