using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Identity.Policies;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Authentication;

/// <summary>CreateInitialOwner, RecoverOwnerPassword and RegenerateRecoveryCode.</summary>
public sealed class FirstRunAndRecoveryHandlerTests
{
    private const string NewPassword = "violet tangerine meadow";

    [Fact]
    public async Task InitialOwner_CreatesOwner_RecoveryHash_Settings_AndAudit_InOneTransaction_WithoutSigningIn()
    {
        await using var harness = PipelineHarness.Create();
        harness.License.Set(LicenseMode.Restricted); // allowed in every license mode

        var result = await harness.Dispatcher.SendAsync(InitialOwner(setup: Setup("  Souk Al Khair  ")), Ct);

        var created = result.Value;
        var owner = harness.Identity.Users.Single();
        owner.Id.ShouldBe(created.OwnerUserId);
        owner.RoleId.ShouldBe(SystemRoles.OwnerId);
        owner.MustChangePassword.ShouldBeFalse();
        owner.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Password));
        harness.SetupLock.Acquisitions.ShouldBe(1);

        var code = created.RecoveryCode.Reveal();
        code.ShouldMatch("^[0-9A-HJKMNP-TV-Z]{5}(-[0-9A-HJKMNP-TV-Z]{5}){3}$");
        created.RecoveryCode.ToString().ShouldBe("***");
        harness.Identity.StagedRecoveryHashes.Single().ShouldBe(FakePasswordHasher.HashOf(OwnerRecoveryCode.Normalize(code)!));

        harness.Settings.StagedBy.ShouldBe(owner.Id);
        harness.Settings.StagedSetup!.Store.Name.ShouldBe("Souk Al Khair");
        harness.Settings.StagedSetup.Currency.Code.ShouldBe("USD");

        var entry = harness.AuditTrail.Staged.Single();
        entry.EventType.ShouldBe(IdentityAuditEvents.UserInitialOwnerCreated);
        entry.ActorUserId.ShouldBe(owner.Id);
        entry.EntityId.ShouldBe(owner.Id.ToString());
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Save", "Commit", "Dispose"]);
        harness.Session.Session.ShouldBeNull();
        harness.SerializedAudit().ShouldNotContain(code);
        harness.SerializedAudit().ShouldNotContain(OwnerRecoveryCode.Normalize(code)!);
    }

    [Fact]
    public async Task InitialOwner_Twice_IsRejected_AfterTakingTheSetupLock()
    {
        await using var harness = PipelineHarness.Create();
        (await harness.Dispatcher.SendAsync(InitialOwner(), Ct)).IsSuccess.ShouldBeTrue();

        var second = await harness.Dispatcher.SendAsync(InitialOwner("rogue"), Ct);

        second.Error!.Code.ShouldBe(IdentityErrorCodes.SetupAlreadyCompleted);
        second.Error.Category.ShouldBe(ErrorCategory.BusinessRule);
        harness.SetupLock.Acquisitions.ShouldBe(2);
        harness.Identity.Users.Count.ShouldBe(1);
        harness.UnitOfWork.Events.TakeLast(3).ShouldBe(["Begin", "Rollback", "Dispose"]);
    }

    [Fact]
    public async Task InitialOwner_PasswordContainingTheStoreName_IsAValidationError()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(InitialOwner(password: "souk khair forever", setup: Setup("Souk Khair")), Ct);

        result.Error!.FieldErrors![nameof(CreateInitialOwnerCommand.Password)].ShouldContain(IdentityErrorCodes.PasswordContainsStoreName);
        harness.Identity.Users.ShouldBeEmpty();
    }

    public static TheoryData<string, Func<InitialBusinessSetup, InitialBusinessSetup>> InvalidSetups => new()
    {
        { "Setup.Store.Name", s => s with { Store = s.Store with { Name = "  " } } },
        { "Setup.Store.Address", s => s with { Store = s.Store with { Address = new string('a', 201) } } },
        { "Setup.Store.TimeZone", s => s with { Store = s.Store with { TimeZone = "Mars/Olympus_Mons" } } },
        { "Setup.Store.DefaultUiLanguage", s => s with { Store = s.Store with { DefaultUiLanguage = "fr" } } },
        { "Setup.ReceiptLanguage", s => s with { ReceiptLanguage = "de" } },
        { "Setup.Currency.Code", s => s with { Currency = s.Currency with { Code = "usd" } } },
        { "Setup.Currency.Symbol", s => s with { Currency = s.Currency with { Symbol = "123456789" } } },
        { "Setup.Currency.MinorUnits", s => s with { Currency = s.Currency with { MinorUnits = 4 } } },
        { "Setup.Currency.GroupSeparator", s => s with { Currency = s.Currency with { GroupSeparator = "." } } },
        { "Setup.Currency.DecimalSeparator", s => s with { Currency = s.Currency with { DecimalSeparator = ".." } } },
        { "Setup.Currency.CashDenominations", s => s with { Currency = s.Currency with { CashDenominations = [5m, 1m] } } },
        { "Setup.Currency.CashDenominations", s => s with { Currency = s.Currency with { CashDenominations = [0m, 1m] } } },
    };

    [Theory]
    [MemberData(nameof(InvalidSetups))]
    public async Task InitialOwner_InvalidStoreSetup_IsAValidationErrorOnTheField(string field, Func<InitialBusinessSetup, InitialBusinessSetup> mutate)
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(InitialOwner(setup: mutate(Setup())), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors!.Keys.ShouldBe([field]);
        harness.SetupLock.Acquisitions.ShouldBe(0);
    }

    [Theory]
    [InlineData("ab", nameof(CreateInitialOwnerCommand.Username), IdentityErrorCodes.InvalidUsername)]
    [InlineData("owner", nameof(CreateInitialOwnerCommand.Password), IdentityErrorCodes.PasswordTooShort)]
    public async Task InitialOwner_InvalidAccountFields_AreValidationErrors(string username, string field, string code)
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(InitialOwner(username, password: field == "Password" ? "" : Password), Ct);

        result.Error!.FieldErrors![field].ShouldBe([code]);
    }

    [Fact]
    public async Task Recovery_WithValidCode_SetsPassword_ClearsLockout_ConsumesTheCode_AndReturnsANewOne()
    {
        await using var harness = PipelineHarness.Create();
        var created = (await harness.Dispatcher.SendAsync(InitialOwner(), Ct)).Value;
        var owner = harness.Identity.Users.Single();
        owner.RecordFailedLogin(harness.Clock.UtcNow.AddMinutes(10), harness.Clock.UtcNow);
        var typed = created.RecoveryCode.Reveal().Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant();

        var recovered = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("OWNER", Secret(typed), Secret(NewPassword)), Ct);

        var result = recovered.Value;
        result.OwnerUserId.ShouldBe(owner.Id);
        result.NewRecoveryCode.Reveal().ShouldNotBe(created.RecoveryCode.Reveal());
        owner.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(NewPassword));
        owner.MustChangePassword.ShouldBeFalse();
        owner.LockedUntil.ShouldBeNull();
        owner.FailedLoginCount.ShouldBe(0);
        harness.AuditTrail.Staged[^1].EventType.ShouldBe(IdentityAuditEvents.RecoveryCodeUsed);
        harness.AuditTrail.Staged[^1].EntityId.ShouldBe(owner.Id.ToString());
        harness.Identity.Recovery!.CodeHash.ShouldBe(FakePasswordHasher.HashOf(OwnerRecoveryCode.Normalize(result.NewRecoveryCode.Reveal())!));
        (await harness.LoginAsync("owner", NewPassword)).IsSuccess.ShouldBeTrue();
        harness.SerializedAudit().ShouldNotContain(NewPassword);
        harness.SerializedAudit().ShouldNotContain(OwnerRecoveryCode.Normalize(result.NewRecoveryCode.Reveal())!);

        // Single use: the old code is now a wrong code (counted).
        var reused = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", created.RecoveryCode, Secret("another fine passphrase")), Ct);
        reused.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryCodeInvalid);
        harness.Counters.Committed[^1].Values!.FailedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Recovery_WrongCodes_CountGlobally_LockAfterFive_AndRefuseWithoutVerifyingWhileLocked()
    {
        await using var harness = PipelineHarness.Create();
        var created = (await harness.Dispatcher.SendAsync(InitialOwner(), Ct)).Value;
        var wrong = OwnerRecoveryCode.Generate();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var result = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", Secret(wrong), Secret(NewPassword)), Ct);
            result.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryCodeInvalid);
            harness.ApplyLastRecoveryWrite();
        }

        var fifth = harness.Counters.Committed[^1];
        fifth.CounterKind.ShouldBe(SecurityCounterKinds.FailedRecovery);
        fifth.SubjectId.ShouldBeNull();
        fifth.Values!.LockedUntil.ShouldBe(harness.Clock.UtcNow + TimeSpan.FromMinutes(1));
        fifth.FailureAudit.EventType.ShouldBe(IdentityAuditEvents.RecoveryCodeUseFailed);
        fifth.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.InvalidCode);

        var verifications = harness.Hasher.Verifications;
        var locked = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", created.RecoveryCode, Secret(NewPassword)), Ct);
        locked.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryLocked);
        locked.Error.Args!["LockedUntil"].ShouldBe(fifth.Values.LockedUntil!.Value);
        harness.Hasher.Verifications.ShouldBe(verifications);
        harness.Counters.Committed[^1].Values.ShouldBeNull();
        harness.UnitOfWork.SaveCount().ShouldBe(1); // only the setup
        harness.SerializedAudit().ShouldNotContain(wrong);
    }

    [Fact]
    public async Task Recovery_MalformedCode_IsAWrongCode_DummyVerified_AndCounted()
    {
        await using var harness = PipelineHarness.Create();
        await harness.Dispatcher.SendAsync(InitialOwner(), Ct);

        var result = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", Secret("not-a-code"), Secret(NewPassword)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryCodeInvalid);
        harness.Hasher.DummyVerifications.ShouldBe(1);
        harness.Counters.Committed.Single().Values!.FailedCount.ShouldBe(1);
    }

    [Theory]
    [InlineData("cashier")]
    [InlineData("nobody")]
    [InlineData("disabledowner")]
    public async Task Recovery_ValidCode_ButNotAnActiveOwner_IsRejected_NotCounted_CodeNotConsumed(string username)
    {
        await using var harness = PipelineHarness.Create();
        var created = (await harness.Dispatcher.SendAsync(InitialOwner(), Ct)).Value;
        harness.Identity.Seed("cashier", SystemRoles.CashierId);
        harness.Identity.Seed("disabledowner", SystemRoles.OwnerId, active: false);
        var recoveryHash = harness.Identity.Recovery!.CodeHash;

        var result = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand(username, created.RecoveryCode, Secret(NewPassword)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryTargetInvalid);
        var write = harness.Counters.Committed.Single();
        write.Values.ShouldBeNull();
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.InvalidTarget);
        harness.Identity.Recovery!.CodeHash.ShouldBe(recoveryHash);
        if (username == "nobody")
        {
            harness.SerializedAudit().ShouldNotContain("nobody");
        }
    }

    [Fact]
    public async Task Recovery_PolicyViolation_IsAnsweredBeforeTheCodeIsChecked()
    {
        await using var harness = PipelineHarness.Create();
        await harness.Dispatcher.SendAsync(InitialOwner(), Ct);

        var result = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", Secret(OwnerRecoveryCode.Generate()), Secret("password1")), Ct);

        result.Error!.FieldErrors![nameof(RecoverOwnerPasswordCommand.NewPassword)].ShouldContain(IdentityErrorCodes.PasswordTooCommon);
        harness.Counters.Committed.ShouldBeEmpty();
        harness.Hasher.Verifications.ShouldBe(0);
    }

    [Fact]
    public async Task Recovery_BeforeSetup_IsNotConfigured()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new RecoverOwnerPasswordCommand("owner", Secret(OwnerRecoveryCode.Generate()), Secret(NewPassword)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.RecoveryNotConfigured);
    }

    [Fact]
    public async Task Regenerate_WithStepUp_StagesANewHash_AuditsWithoutTheCode_InATransaction()
    {
        await using var harness = PipelineHarness.Create();
        var created = (await harness.Dispatcher.SendAsync(InitialOwner(), Ct)).Value;
        var owner = (await harness.LoginAsync("owner")).Value;
        var grant = (await harness.Dispatcher.SendAsync(new RequestOverrideCommand(
            "settings.manage", nameof(RegenerateRecoveryCodeCommand), "owner", Secret(Password)), Ct)).Value;

        var issued = (await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(grant.GrantId), Ct)).Value;

        var code = issued.RecoveryCode.Reveal();
        code.ShouldNotBe(created.RecoveryCode.Reveal());
        harness.Identity.Recovery!.CodeHash.ShouldBe(FakePasswordHasher.HashOf(OwnerRecoveryCode.Normalize(code)!));
        var entry = harness.AuditTrail.Staged[^1];
        entry.EventType.ShouldBe(IdentityAuditEvents.RecoveryCodeRegenerated);
        entry.EntityId.ShouldBe(owner.UserId.ToString());
        harness.UnitOfWork.Events.TakeLast(4).ShouldBe(["Begin", "Save", "Commit", "Dispose"]);
        harness.SerializedAudit().ShouldNotContain(OwnerRecoveryCode.Normalize(code)!);
    }
}
