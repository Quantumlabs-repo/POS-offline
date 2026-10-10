using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Authentication;

/// <summary>ChangeOwnPassword (incl. the forced change after a temporary password) and ChangeOwnLanguage.</summary>
public sealed class OwnAccountHandlerTests
{
    private const string NewPassword = "violet tangerine meadow";

    [Fact]
    public async Task MustChangePassword_GatesEverythingElse_UntilThePasswordIsChanged()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("owner", SystemRoles.OwnerId);
        user.ChangePasswordHash(FakePasswordHasher.HashOf(Password), mustChangePassword: true, harness.Clock.UtcNow);

        var login = (await harness.LoginAsync("owner")).Value;
        var gated = await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(), Ct);
        var change = await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(Password), Secret(NewPassword)), Ct);
        var afterwards = await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(), Ct);

        login.MustChangePassword.ShouldBeTrue();
        gated.Error!.Code.ShouldBe(ErrorCodes.PasswordChangeRequired);
        change.IsSuccess.ShouldBeTrue();
        harness.Session.MustChangePassword.ShouldBeFalse();
        user.MustChangePassword.ShouldBeFalse();
        user.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(NewPassword));
        var entry = harness.AuditTrail.Staged[^1];
        entry.EventType.ShouldBe(IdentityAuditEvents.UserPasswordChanged);
        entry.Metadata["forced"].ShouldBe(true);
        afterwards.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired); // past the gate; the step-up rule applies
        harness.SerializedAudit().ShouldNotContain(NewPassword);
        harness.SerializedAudit().ShouldNotContain(Password);
    }

    [Fact]
    public async Task WrongCurrentPassword_IsRejected_CountedAndAudited_NothingSaved()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        var saves = harness.UnitOfWork.SaveCount();

        var result = await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(WrongPassword), Secret(NewPassword)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.CurrentPasswordIncorrect);
        result.Error.Category.ShouldBe(ErrorCategory.BusinessRule);
        user.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Password));
        harness.UnitOfWork.SaveCount().ShouldBe(saves);
        var write = harness.Counters.Committed.Single();
        write.Values!.FailedCount.ShouldBe(1);
        write.FailureAudit.EventType.ShouldBe(IdentityAuditEvents.UserLoginFailed);
        write.FailureAudit.Metadata["flow"].ShouldBe("change_password");
    }

    [Fact]
    public async Task RepeatedWrongCurrentPasswords_LockTheAccount_AndALockedAccountCannotGuessAgain()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            (await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(WrongPassword), Secret(NewPassword)), Ct)).IsFailure.ShouldBeTrue();
            harness.ApplyLastCounterWrite(user);
        }

        var locked = await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(Password), Secret(NewPassword)), Ct);

        user.LockedUntil.ShouldNotBeNull();
        locked.Error!.Code.ShouldBe(IdentityErrorCodes.AccountLocked);
        user.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Password));
        harness.Counters.Committed.Count.ShouldBe(5);
    }

    [Theory]
    [InlineData("alice-is-great-1", IdentityErrorCodes.PasswordContainsUsername)]
    [InlineData("my corner shop pw", IdentityErrorCodes.PasswordContainsStoreName)]
    [InlineData("password1", IdentityErrorCodes.PasswordTooCommon)]
    [InlineData("short", IdentityErrorCodes.PasswordTooShort)]
    public async Task NewPassword_MustSatisfyThePolicy(string newPassword, string code)
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("alice", SystemRoles.CashierId);

        var result = await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(Password), Secret(newPassword)), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors![nameof(ChangeOwnPasswordCommand.NewPassword)].ShouldContain(code);
    }

    [Fact]
    public async Task NewPassword_EqualToCurrent_IsRejectedByTheValidator()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("alice", SystemRoles.CashierId);

        var result = await harness.Dispatcher.SendAsync(new ChangeOwnPasswordCommand(Secret(Password), Secret(Password)), Ct);

        result.Error!.FieldErrors![nameof(ChangeOwnPasswordCommand.NewPassword)].ShouldBe([IdentityErrorCodes.PasswordSameAsCurrent]);
    }

    [Fact]
    public async Task ChangeOwnLanguage_SavesUserAndSession_ReturnsEffectiveLanguage()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        var audited = harness.AuditTrail.Staged.Count;

        var arabic = await harness.Dispatcher.SendAsync(new ChangeOwnLanguageCommand("ar"), Ct);
        var storeDefault = await harness.Dispatcher.SendAsync(new ChangeOwnLanguageCommand(null), Ct);
        var invalid = await harness.Dispatcher.SendAsync(new ChangeOwnLanguageCommand("fr"), Ct);

        arabic.Value.ShouldBe("ar");
        storeDefault.Value.ShouldBe(harness.Settings.Store.DefaultUiLanguage);
        user.PreferredLanguage.ShouldBeNull();
        harness.Session.PreferredLanguage.ShouldBeNull();
        invalid.Error!.FieldErrors![nameof(ChangeOwnLanguageCommand.Language)].ShouldBe([IdentityErrorCodes.UnsupportedLanguage]);
        harness.AuditTrail.Staged.Count.ShouldBe(audited); // not audited (U1)
        harness.Session.Has(PermissionCodes.SalesCreate).ShouldBeTrue();
    }
}
