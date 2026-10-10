using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Authentication;

public sealed class RequestOverrideHandlerTests
{
    private static RequestOverrideCommand Override(string approver, string password = Password, string permission = PermissionCodes.SalesReceiptReprint, string requestName = nameof(ReprintProbeCommand))
        => new(permission, requestName, approver, Secret(password));

    [Fact]
    public async Task ManagerOverride_IssuesSingleUseGrant_BoundToTheRequest_AndAuditsGranted()
    {
        await using var harness = PipelineHarness.Create();
        var cashier = await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        var manager = harness.Identity.Seed("manager", SystemRoles.ManagerId);

        var required = await harness.Dispatcher.SendAsync(new ReprintProbeCommand(), Ct);
        var issued = (await harness.Dispatcher.SendAsync(Override("Manager"), Ct)).Value;
        var otherRequest = await harness.Dispatcher.SendAsync(new OtherReprintProbeCommand(issued.GrantId), Ct);
        var admitted = await harness.Dispatcher.SendAsync(new ReprintProbeCommand(issued.GrantId), Ct);
        var reused = await harness.Dispatcher.SendAsync(new ReprintProbeCommand(issued.GrantId), Ct);

        required.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
        issued.Kind.ShouldBe(OverrideGrantKind.Override);
        issued.ExpiresAt.ShouldBe(harness.Clock.UtcNow + OverrideGrant.Lifetime);
        otherRequest.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
        admitted.IsSuccess.ShouldBeTrue();
        reused.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);

        var granted = harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.OverrideGranted);
        granted.ApproverUserId.ShouldBe(manager.Id);
        granted.ActorUserId.ShouldBeNull(); // the requester (current user) is the actor
        granted.Metadata["permission"].ShouldBe(PermissionCodes.SalesReceiptReprint);
        granted.Metadata["requestName"].ShouldBe(nameof(ReprintProbeCommand));
        granted.Metadata["kind"].ShouldBe("override");
        harness.Session.Session!.UserId.ShouldBe(cashier.Id);
    }

    [Fact]
    public async Task ExpiredGrant_IsNotAccepted()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        harness.Identity.Seed("manager", SystemRoles.ManagerId);

        var issued = (await harness.Dispatcher.SendAsync(Override("manager"), Ct)).Value;
        harness.Clock.Advance(OverrideGrant.Lifetime);

        (await harness.Dispatcher.SendAsync(new ReprintProbeCommand(issued.GrantId), Ct)).Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
    }

    [Fact]
    public async Task WrongApproverPassword_CountsAgainstTheApprover_AndLocksAfterFive()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        var manager = harness.Identity.Seed("manager", SystemRoles.ManagerId);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var result = await harness.Dispatcher.SendAsync(Override("manager", WrongPassword), Ct);
            result.Error!.Code.ShouldBe(IdentityErrorCodes.OverrideInvalidCredentials);
            harness.ApplyLastCounterWrite(manager);
        }

        var write = harness.Counters.Committed[^1];
        write.SubjectId.ShouldBe(manager.Id);
        write.FailureAudit.EventType.ShouldBe(IdentityAuditEvents.OverrideDenied);
        write.FailureAudit.ApproverUserId.ShouldBe(manager.Id);
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.InvalidPassword);
        write.AdditionalAudit.Single().EventType.ShouldBe(IdentityAuditEvents.UserLockedOut);
        manager.LockedUntil.ShouldNotBeNull();

        var locked = await harness.Dispatcher.SendAsync(Override("manager"), Ct);
        locked.Error!.Code.ShouldBe(IdentityErrorCodes.AccountLocked);
        harness.AuditTrail.Staged.ShouldNotContain(e => e.EventType == IdentityAuditEvents.OverrideGranted);
        harness.SerializedAudit().ShouldNotContain(WrongPassword);
    }

    [Fact]
    public async Task ApproverWithoutThePermission_IsNotAuthorized_NoGrant()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        var other = harness.Identity.Seed("cashier2", SystemRoles.CashierId);

        var result = await harness.Dispatcher.SendAsync(Override("cashier2"), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.OverrideApproverNotAuthorized);
        var write = harness.Counters.Committed.Single();
        write.Values.ShouldBeNull();
        write.FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.ApproverNotAuthorized);
        write.FailureAudit.ApproverUserId.ShouldBe(other.Id);
        harness.UnitOfWork.SaveCount().ShouldBe(1); // only the login
    }

    [Fact]
    public async Task NonEligiblePermission_IsNotAllowed_BeforeAnyVerification()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        harness.Identity.Seed("owner", SystemRoles.OwnerId);
        var verifications = harness.Hasher.Verifications;

        var result = await harness.Dispatcher.SendAsync(Override("owner", permission: PermissionCodes.InventoryReconcile, requestName: "RebuildInventoryCacheCommand"), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.OverrideNotAllowed);
        harness.Hasher.Verifications.ShouldBe(verifications);
        harness.Hasher.DummyVerifications.ShouldBe(0);
        harness.Counters.Committed.Single().FailureAudit.Metadata["reason"].ShouldBe(IdentityAuditEvents.Reasons.NotOverrideEligible);
    }

    [Fact]
    public async Task UnknownApprover_PerformsDummyVerification_AndRecordsNoUsername()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);

        var result = await harness.Dispatcher.SendAsync(Override("ghost-approver"), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.OverrideInvalidCredentials);
        harness.Hasher.DummyVerifications.ShouldBe(1);
        var write = harness.Counters.Committed.Single();
        write.SubjectId.ShouldBeNull();
        write.Values.ShouldBeNull();
        harness.SerializedAudit().ShouldNotContain("ghost-approver");
    }

    [Fact]
    public async Task StepUp_WithOwnPassword_AdmitsTheStepUpCommandOnce()
    {
        await using var harness = PipelineHarness.Create();
        var owner = await harness.SignInAsAsync("owner", SystemRoles.OwnerId);
        harness.Identity.Recovery = new(FakePasswordHasherHash("OLD"), 0, null, harness.Clock.UtcNow);

        var withoutGrant = await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(), Ct);
        var issued = (await harness.Dispatcher.SendAsync(
            Override("OWNER", permission: PermissionCodes.SettingsManage, requestName: nameof(RegenerateRecoveryCodeCommand)), Ct)).Value;
        var admitted = await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(issued.GrantId), Ct);
        var reused = await harness.Dispatcher.SendAsync(new RegenerateRecoveryCodeCommand(issued.GrantId), Ct);

        withoutGrant.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        issued.Kind.ShouldBe(OverrideGrantKind.StepUp);
        admitted.IsSuccess.ShouldBeTrue();
        reused.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        var granted = harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.OverrideGranted);
        granted.Metadata["kind"].ShouldBe("step_up");
        granted.ApproverUserId.ShouldBe(owner.Id);
    }

    [Fact]
    public async Task StepUp_ForAPermissionTheUserDoesNotHold_IsNotAuthorized()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("manager", SystemRoles.ManagerId);

        var result = await harness.Dispatcher.SendAsync(
            Override("manager", permission: PermissionCodes.SettingsManage, requestName: nameof(RegenerateRecoveryCodeCommand)), Ct);

        result.Error!.Code.ShouldBe(IdentityErrorCodes.OverrideApproverNotAuthorized);
    }

    [Theory]
    [InlineData("no.such.permission", nameof(ReprintProbeCommand), nameof(RequestOverrideCommand.Permission))]
    [InlineData(PermissionCodes.SalesReceiptReprint, "reprintProbeCommand", nameof(RequestOverrideCommand.RequestName))]
    [InlineData(PermissionCodes.SalesReceiptReprint, "ReprintProbe", nameof(RequestOverrideCommand.RequestName))]
    [InlineData(PermissionCodes.SalesReceiptReprint, "Reprint.ProbeCommand", nameof(RequestOverrideCommand.RequestName))]
    public async Task MalformedRequest_IsAValidationError(string permission, string requestName, string field)
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("cashier", SystemRoles.CashierId);
        harness.Identity.Seed("manager", SystemRoles.ManagerId);

        var result = await harness.Dispatcher.SendAsync(Override("manager", permission: permission, requestName: requestName), Ct);

        result.Error!.FieldErrors![field].ShouldBe([IdentityErrorCodes.InvalidOverrideRequest]);
        harness.Counters.Committed.ShouldBeEmpty();
    }

    private static string FakePasswordHasherHash(string secret) => Fakes.Identity.FakePasswordHasher.HashOf(secret);
}
