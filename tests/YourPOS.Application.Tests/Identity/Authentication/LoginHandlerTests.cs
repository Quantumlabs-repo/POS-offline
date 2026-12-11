using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Abstractions.Settings;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Licensing;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Authentication;

public sealed class LoginHandlerTests
{
    [Fact]
    public async Task Success_BeginsSession_WithRolePermissions_StoreLanguage_AndAuditsAfterOneSave()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("Alice", SystemRoles.CashierId);
        harness.Settings.Store = harness.Settings.Store with { DefaultUiLanguage = "ar" };
        harness.Settings.Security = new SecuritySettings(7);

        var result = await harness.LoginAsync("alice");

        var login = result.Value;
        login.UserId.ShouldBe(user.Id);
        login.Username.ShouldBe("Alice");
        login.RoleId.ShouldBe(SystemRoles.CashierId);
        login.Permissions.ShouldBe(Defaults(SystemRole.Cashier), ignoreOrder: true);
        login.EffectiveLanguage.ShouldBe("ar");
        login.IdleLockMinutes.ShouldBe(7);
        login.MustChangePassword.ShouldBeFalse();

        var session = harness.Session.Session.ShouldNotBeNull();
        session.SessionId.ShouldBe(login.SessionId);
        session.RoleId.ShouldBe(SystemRoles.CashierId);
        session.AuthenticatedAtUtc.ShouldBe(harness.Clock.UtcNow);
        harness.Session.Has(PermissionCodes.SalesCreate).ShouldBeTrue();
        harness.Session.Has(PermissionCodes.UsersManage).ShouldBeFalse();

        harness.UnitOfWork.Events.ShouldBe(["Save"]);
        harness.Counters.Committed.ShouldBeEmpty();
        var entry = harness.AuditTrail.Staged.Single();
        entry.EventType.ShouldBe(IdentityAuditEvents.UserLoggedIn);
        entry.EntityType.ShouldBe(IdentityAuditEvents.UserEntity);
        entry.EntityId.ShouldBe(user.Id.ToString());
        entry.ActorUserId.ShouldBe(user.Id);
        entry.ActorSessionId.ShouldBe(login.SessionId);
    }

    [Fact]
    public async Task Success_UsesPreferredLanguage_AndOwnerHoldsEveryCatalogPermission()
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("owner", SystemRoles.OwnerId, language: "ar");

        var login = (await harness.LoginAsync("owner")).Value;

        login.EffectiveLanguage.ShouldBe("ar");
        login.Permissions.Count.ShouldBe(PermissionCatalog.All.Count);
        harness.Session.PreferredLanguage.ShouldBe("ar");
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("ab")]
    public async Task UnknownOrMalformedUsername_PerformsDummyVerification_GenericError_AuditWithoutUsername(string username)
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("alice", SystemRoles.CashierId);

        var result = await harness.LoginAsync(username);

        result.Error!.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Error.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        harness.Hasher.DummyVerifications.ShouldBe(1);
        harness.Hasher.Verifications.ShouldBe(0);
        harness.UnitOfWork.Events.ShouldBeEmpty();
        harness.AuditTrail.Staged.ShouldBeEmpty();
        harness.Session.Session.ShouldBeNull();

        var write = harness.Counters.Committed.Single();
        write.CounterKind.ShouldBe(SecurityCounterKinds.FailedLogin);
        write.SubjectId.ShouldBeNull();
        write.Values.ShouldBeNull();
        write.FailureAudit.EventType.ShouldBe(IdentityAuditEvents.UserLoginFailed);
        write.FailureAudit.EntityId.ShouldBeNull();
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.UnknownUser);
        write.FailureAudit.Metadata.ShouldNotContainKey("username");
        harness.SerializedAudit().ShouldNotContain(username);
    }

    [Fact]
    public async Task WrongPassword_IsSameErrorAsUnknownUser_CountsThroughCounterWriter_WithoutSaving()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId);

        var result = await harness.LoginAsync("ALICE", WrongPassword);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        result.Error.Category.ShouldBe(ErrorCategory.BusinessRule);
        harness.UnitOfWork.Events.ShouldBeEmpty();
        harness.AuditTrail.Staged.ShouldBeEmpty();
        user.FailedLoginCount.ShouldBe(0); // the tracked entity is not touched; only the writer persists the counter
        var write = harness.Counters.Committed.Single();
        write.SubjectId.ShouldBe(user.Id);
        write.Values.ShouldBe(new SecurityCounterValues(1, null, harness.Clock.UtcNow));
        write.AdditionalAudit.ShouldBeEmpty();
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.InvalidPassword);
        write.FailureAudit.Metadata["username"].ShouldBe("alice");
        write.FailureAudit.EntityId.ShouldBe(user.Id.ToString());
    }

    [Fact]
    public async Task Lockout_StartsOnFifthFailure_RefusesWithoutHashingWhileActive_AndDoublesAfterExpiry()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await harness.LoginAsync("alice", WrongPassword);
            harness.Counters.Committed[^1].Values!.LockedUntil.ShouldBeNull();
            harness.ApplyLastCounterWrite(user);
        }

        await harness.LoginAsync("alice", WrongPassword);
        var fifth = harness.Counters.Committed[^1];
        fifth.Values!.FailedCount.ShouldBe(5);
        fifth.Values.LockedUntil.ShouldBe(harness.Clock.UtcNow + TimeSpan.FromMinutes(1));
        var lockedOut = fifth.AdditionalAudit.Single();
        lockedOut.EventType.ShouldBe(IdentityAuditEvents.UserLockedOut);
        lockedOut.EntityId.ShouldBe(user.Id.ToString());
        harness.ApplyLastCounterWrite(user);

        // While locked: even the right password is refused, without verifying and without counting.
        var verifications = harness.Hasher.Verifications;
        var locked = await harness.LoginAsync("alice");
        locked.Error!.Code.ShouldBe(IdentityErrorCodes.AccountLocked);
        locked.Error.Args!["LockedUntil"].ShouldBe(user.LockedUntil!.Value);
        harness.Hasher.Verifications.ShouldBe(verifications);
        harness.Counters.Committed[^1].Values.ShouldBeNull();
        harness.Counters.Committed[^1].FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.LockedOut);
        harness.Session.Session.ShouldBeNull();

        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await harness.LoginAsync("alice", WrongPassword);
        harness.Counters.Committed[^1].Values!.LockedUntil.ShouldBe(harness.Clock.UtcNow + TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task Success_AfterFailures_ClearsCounter_InTheSavedChange()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId);
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await harness.LoginAsync("alice", WrongPassword);
            harness.ApplyLastCounterWrite(user);
        }

        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        (await harness.LoginAsync("alice")).IsSuccess.ShouldBeTrue();

        user.FailedLoginCount.ShouldBe(0);
        user.LockedUntil.ShouldBeNull();
        harness.UnitOfWork.Events.ShouldBe(["Save"]);
    }

    [Fact]
    public async Task LegacyHash_IsRehashedWithCurrentParameters_AndSaved()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId);
        user.ChangePasswordHash(FakePasswordHasher.LegacyHashOf(Password), mustChangePassword: false, harness.Clock.UtcNow);

        (await harness.LoginAsync("alice")).IsSuccess.ShouldBeTrue();

        user.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Password));
        harness.UnitOfWork.SaveCount().ShouldBe(1);
    }

    [Fact]
    public async Task UnsupportedHashFormat_FailsClosed_LogsError_AndDoesNotCount()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId);
        user.ChangePasswordHash("$argon9$v=7$whatever", mustChangePassword: false, harness.Clock.UtcNow);

        var result = await harness.LoginAsync("alice");

        result.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        var write = harness.Counters.Committed.Single();
        write.Values.ShouldBeNull();
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.UnsupportedHashFormat);
        harness.Logs.Records.ShouldContain(r => r.EventId.Id == 4001 && r.Message.Contains(user.Id.ToString(), StringComparison.Ordinal));
        harness.Session.Session.ShouldBeNull();
    }

    [Fact]
    public async Task DisabledUser_RightPassword_IsAccountDisabled_NotCounted_WrongPassword_IsCounted()
    {
        await using var harness = PipelineHarness.Create();
        var user = harness.Identity.Seed("alice", SystemRoles.CashierId, active: false);

        var right = await harness.LoginAsync("alice");
        var wrong = await harness.LoginAsync("alice", WrongPassword);

        right.Error!.Code.ShouldBe(IdentityErrorCodes.AccountDisabled);
        right.Error.Category.ShouldBe(ErrorCategory.BusinessRule);
        harness.Counters.Committed[0].Values.ShouldBeNull();
        harness.Counters.Committed[0].FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.AccountDisabled);
        wrong.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        harness.Counters.Committed[1].Values!.FailedCount.ShouldBe(1);
        harness.Counters.Committed[1].SubjectId.ShouldBe(user.Id);
        harness.Session.Session.ShouldBeNull();
        harness.UnitOfWork.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task SwitchUser_AuditsLogoutOfPreviousUserFirst_EndsPreviousSession_AndClearsGrants()
    {
        await using var harness = PipelineHarness.Create();
        var alice = harness.Identity.Seed("alice", SystemRoles.CashierId);
        var bob = harness.Identity.Seed("bob", SystemRoles.ManagerId);
        var first = (await harness.LoginAsync("alice")).Value;
        var grant = new OverrideGrant(Guid.NewGuid(), OverrideGrantKind.Override, PermissionCodes.ReturnsCreate, "X", alice.Id, bob.Id, harness.Clock.UtcNow.AddMinutes(1));
        harness.Grants.Add(grant);
        harness.Session.Lock(); // switch user from the lock screen

        var second = (await harness.LoginAsync("bob")).Value;

        var staged = harness.AuditTrail.Staged;
        staged.Select(e => e.EventType).ShouldBe([IdentityAuditEvents.UserLoggedIn, IdentityAuditEvents.UserLoggedOut, IdentityAuditEvents.UserLoggedIn]);
        staged[1].Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.SwitchUser);
        staged[1].ActorUserId.ShouldBe(alice.Id);
        staged[1].ActorSessionId.ShouldBe(first.SessionId);
        staged[1].EntityId.ShouldBe(alice.Id.ToString());
        staged[2].ActorUserId.ShouldBe(bob.Id);
        staged[2].ActorSessionId.ShouldBe(second.SessionId);
        harness.Session.Session!.UserId.ShouldBe(bob.Id);
        harness.Session.IsLocked.ShouldBeFalse();
        harness.Grants.TryPeek(grant.GrantId, grant.Permission, alice.Id, "X", out _).ShouldBeFalse();
        harness.UnitOfWork.SaveCount().ShouldBe(2);
    }

    [Fact]
    public async Task FailedSave_LeavesNoSession()
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("alice", SystemRoles.CashierId);
        harness.UnitOfWork.ThrowOnSave = new InvalidOperationException("database down");

        var result = await harness.LoginAsync("alice");

        result.IsFailure.ShouldBeTrue();
        harness.Session.Session.ShouldBeNull();
    }

    [Fact]
    public async Task Login_IsAllowedInRestrictedMode()
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("owner", SystemRoles.OwnerId);
        harness.License.Set(Abstractions.Licensing.LicenseMode.Restricted);

        (await harness.LoginAsync("owner")).IsSuccess.ShouldBeTrue();
        RestrictedModePolicy.Blocks(harness.License.Current, typeof(LoginCommand)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("", Password, nameof(LoginCommand.Username), IdentityErrorCodes.InvalidUsername)]
    [InlineData("alice", "", nameof(LoginCommand.Password), IdentityErrorCodes.InvalidCredentials)]
    public async Task EmptyFields_AreValidationErrors_AndNotAttempts(string username, string password, string field, string code)
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("alice", SystemRoles.CashierId);

        var result = await harness.LoginAsync(username, password);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors![field].ShouldBe([code]);
        harness.Counters.Committed.ShouldBeEmpty();
        harness.Hasher.Verifications.ShouldBe(0);
    }

    [Fact]
    public async Task AbsurdlyLongPassword_IsRejectedBeforeHashing()
    {
        await using var harness = PipelineHarness.Create();
        harness.Identity.Seed("alice", SystemRoles.CashierId);

        var result = await harness.LoginAsync("alice", new string('x', AuthenticationSupport.MaximumSecretInputLength + 1));

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        harness.Hasher.Verifications.ShouldBe(0);
    }
}
