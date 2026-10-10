using YourPOS.Application.Abstractions.Audit;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Authentication;

/// <summary>Logout, lock, unlock and the current-session query.</summary>
public sealed class SessionHandlerTests
{
    [Fact]
    public async Task Logout_AuditsReason_SavesFirst_EndsSession_AndDropsGrants()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        var grant = new OverrideGrant(Guid.NewGuid(), OverrideGrantKind.StepUp, "sales.create", "XCommand", user.Id, user.Id, harness.Clock.UtcNow.AddMinutes(1));
        harness.Grants.Add(grant);

        var result = await harness.Dispatcher.SendAsync(new LogoutCommand(LogoutReason.Idle), Ct);

        result.IsSuccess.ShouldBeTrue();
        harness.Session.Session.ShouldBeNull();
        harness.Grants.TryPeek(grant.GrantId, grant.Permission, user.Id, grant.RequestName, out _).ShouldBeFalse();
        var entry = harness.AuditTrail.Staged[^1];
        entry.EventType.ShouldBe(IdentityAuditEvents.UserLoggedOut);
        entry.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.Idle);
        entry.EntityId.ShouldBe(user.Id.ToString());
        harness.UnitOfWork.SaveCount().ShouldBe(2);
    }

    [Fact]
    public async Task Logout_WhenSaveFails_KeepsTheSession()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        harness.UnitOfWork.ThrowOnSave = new InvalidOperationException("down");

        (await harness.Dispatcher.SendAsync(new LogoutCommand(), Ct)).IsFailure.ShouldBeTrue();

        harness.Session.Session.ShouldNotBeNull();
    }

    [Fact]
    public async Task Lock_AuditsAndLocks_SecondLockIsANoOp_AndOtherRequestsAreRefused()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("alice", SystemRoles.CashierId);

        (await harness.Dispatcher.SendAsync(new LockSessionCommand(SessionLockReason.WindowsLock), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.SendAsync(new LockSessionCommand(), Ct)).IsSuccess.ShouldBeTrue();
        var refused = await harness.Dispatcher.SendAsync(new ChangeOwnLanguageCommand("ar"), Ct);
        var current = await harness.Dispatcher.QueryAsync(new GetCurrentSessionQuery(), Ct);

        harness.Session.IsLocked.ShouldBeTrue();
        harness.AuditTrail.Staged.Count(e => e.EventType == IdentityAuditEvents.SessionLocked).ShouldBe(1);
        harness.AuditTrail.Staged[^1].Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.WindowsLock);
        refused.Error!.Code.ShouldBe(ErrorCodes.SessionLocked);
        current.Value.IsLocked.ShouldBeTrue();
        current.Value.Username.ShouldBe("alice");
    }

    [Fact]
    public async Task Unlock_WhenNotLocked_IsSessionNotLocked_WithoutVerification()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        var verifications = harness.Hasher.Verifications;

        var result = await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(Password)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.SessionNotLocked);
        harness.Hasher.Verifications.ShouldBe(verifications);
        harness.Counters.Committed.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unlock_WrongPassword_CountsAgainstTheUser_WithUnlockFlow_AndStaysLocked()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        harness.Session.Lock();
        var saves = harness.UnitOfWork.SaveCount();

        var result = await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(WrongPassword)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.InvalidCredentials);
        harness.Session.IsLocked.ShouldBeTrue();
        harness.UnitOfWork.SaveCount().ShouldBe(saves);
        var write = harness.Counters.Committed.Single();
        write.CounterKind.ShouldBe(SecurityCounterKinds.FailedLogin);
        write.SubjectId.ShouldBe(user.Id);
        write.Values!.FailedCount.ShouldBe(1);
        write.FailureAudit.EventType.ShouldBe(IdentityAuditEvents.UserLoginFailed);
        write.FailureAudit.Metadata["flow"].ShouldBe("unlock");
    }

    [Fact]
    public async Task Unlock_FifthFailureLocksTheAccount_ThenEvenTheRightPasswordIsRefusedUntilExpiry()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        harness.Session.Lock();
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(WrongPassword)), Ct);
            harness.ApplyLastCounterWrite(user);
        }

        harness.Counters.Committed[^1].AdditionalAudit.Single().EventType.ShouldBe(IdentityAuditEvents.UserLockedOut);
        var refused = await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(Password)), Ct);
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        var unlocked = await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(Password)), Ct);

        refused.Error!.Code.ShouldBe(IdentityErrorCodes.AccountLocked);
        unlocked.IsSuccess.ShouldBeTrue();
        harness.Session.IsLocked.ShouldBeFalse();
        user.FailedLoginCount.ShouldBe(0);
        harness.AuditTrail.Staged[^1].EventType.ShouldBe(IdentityAuditEvents.SessionUnlocked);
    }

    [Fact]
    public async Task Unlock_RightPassword_SavesAudit_ThenUnlocks()
    {
        await using var harness = PipelineHarness.Create();
        var user = await harness.SignInAsAsync("alice", SystemRoles.CashierId);
        harness.Session.Lock();

        (await harness.Dispatcher.SendAsync(new UnlockSessionCommand(Secret(Password)), Ct)).IsSuccess.ShouldBeTrue();

        harness.Session.IsLocked.ShouldBeFalse();
        harness.Session.Session!.UserId.ShouldBe(user.Id);
        harness.AuditTrail.Staged[^1].EventType.ShouldBe(IdentityAuditEvents.SessionUnlocked);
        harness.UnitOfWork.SaveCount().ShouldBe(2);
        harness.Counters.Committed.ShouldBeEmpty();
    }

    [Fact]
    public async Task SessionCommands_RequireASession()
    {
        await using var harness = PipelineHarness.Create();

        (await harness.Dispatcher.SendAsync(new LogoutCommand(), Ct)).Error!.Code.ShouldBe(ErrorCodes.NotAuthenticated);
        (await harness.Dispatcher.SendAsync(new LockSessionCommand(), Ct)).Error!.Code.ShouldBe(ErrorCodes.NotAuthenticated);
        (await harness.Dispatcher.QueryAsync(new GetCurrentSessionQuery(), Ct)).Error!.Code.ShouldBe(ErrorCodes.NotAuthenticated);
    }

    [Fact]
    public async Task SignInContext_ReportsFirstRun_StoreLanguage_AndName()
    {
        await using var harness = PipelineHarness.Create();
        harness.Settings.Store = harness.Settings.Store with { Name = "Souk", DefaultUiLanguage = "ar" };

        var before = (await harness.Dispatcher.QueryAsync(new GetSignInContextQuery(), Ct)).Value;
        harness.Identity.Seed("owner", SystemRoles.OwnerId);
        var after = (await harness.Dispatcher.QueryAsync(new GetSignInContextQuery(), Ct)).Value;

        before.ShouldBe(new SignInContext(true, "ar", "Souk"));
        after.IsFirstRunSetupRequired.ShouldBeFalse();
    }
}
