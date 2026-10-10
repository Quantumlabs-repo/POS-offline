using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class AuthorizationBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PermissionCommand_WithoutSession_IsNotAuthenticated_AndAudited()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.NotAuthenticated);
        harness.Steps.Steps.ShouldNotContain("Handler");
        harness.Audit.Entries.Single().EventType.ShouldBe("permission.denied");
    }

    [Fact]
    public async Task AuthenticatedUserCommand_RequiresASession()
    {
        await using var harness = PipelineHarness.Create();

        var denied = await harness.Dispatcher.SendAsync(new AuthenticatedCommand(), Ct);
        harness.SignIn();
        var admitted = await harness.Dispatcher.SendAsync(new AuthenticatedCommand(), Ct);

        denied.Error!.Code.ShouldBe(ErrorCodes.NotAuthenticated);
        admitted.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnonymousCommand_RunsWithoutSession()
    {
        await using var harness = PipelineHarness.Create();

        (await harness.Dispatcher.SendAsync(new AnonymousCommand(), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task HeldPermission_IsAdmitted()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.InventoryReconcile);

        (await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct)).IsSuccess.ShouldBeTrue();
        harness.Audit.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task MissingPermission_NotOverrideEligible_IsForbidden_AndWritesPermissionDeniedIndependently()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);

        var result = await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.Forbidden);
        harness.Steps.Steps.ShouldNotContain("Handler");
        harness.UnitOfWork.Events.ShouldBeEmpty();
        var entry = harness.Audit.Entries.Single();
        entry.EventType.ShouldBe("permission.denied");
        entry.Metadata["permission"].ShouldBe(PermissionCodes.InventoryReconcile);
        entry.Metadata["command"].ShouldBe(nameof(ReconcileProbeCommand));
        entry.Metadata["reason"].ShouldBe(ErrorCodes.Forbidden);
        harness.Logs.Records.ShouldContain(r => r.EventId.Id == 1100 && r.Message.Contains(userId.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task MissingPermission_OverrideEligible_ReturnsOverrideRequiredWithPermissionArg()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);

        var result = await harness.Dispatcher.SendAsync(new RefundProbeCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.OverrideRequired);
        result.Error.Args!["Permission"].ShouldBe(PermissionCodes.ReturnsCreate);
        harness.Steps.Steps.ShouldNotContain("Handler");
        harness.Audit.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task OverrideGrant_IsConsumedOnce_AndExposedToTheHandlerScope()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        var approver = Guid.CreateVersion7();
        var grant = Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), userId, approver);

        var first = await harness.Dispatcher.SendAsync(new OverrideProbeCommand(grant.GrantId), Ct);
        var second = await harness.Dispatcher.SendAsync(new OverrideProbeCommand(grant.GrantId), Ct);

        first.IsSuccess.ShouldBeTrue();
        second.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
        harness.Services.GetRequiredService<CorrelationSightings>().Approvers.ShouldBe([approver]);
    }

    [Fact]
    public async Task OverrideGrant_WithoutGrantId_IsNotUsed()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), userId, Guid.CreateVersion7());

        var result = await harness.Dispatcher.SendAsync(new OverrideProbeCommand(null), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
    }

    [Fact]
    public async Task OverrideGrant_ForAnotherUser_AnotherCommand_Expired_OrStepUpKind_IsNotUsed()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        var otherUser = Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), Guid.CreateVersion7(), Guid.CreateVersion7());
        var otherCommand = Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, "ReprintReceiptCommand", userId, Guid.CreateVersion7());
        var wrongKind = Grant(harness, OverrideGrantKind.StepUp, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), userId, userId);
        var expired = Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), userId, Guid.CreateVersion7());
        harness.Clock.Advance(TimeSpan.FromSeconds(61));
        var fresh = Grant(harness, OverrideGrantKind.Override, PermissionCodes.SalesReceiptReprint, nameof(OverrideProbeCommand), userId, Guid.CreateVersion7());

        foreach (var grant in new[] { otherUser, otherCommand, wrongKind, expired })
        {
            (await harness.Dispatcher.SendAsync(new OverrideProbeCommand(grant.GrantId), Ct)).Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
        }

        (await harness.Dispatcher.SendAsync(new OverrideProbeCommand(fresh.GrantId), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task OverrideGrant_DoesNotAdmitNonEligiblePermission()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn();
        Grant(harness, OverrideGrantKind.Override, PermissionCodes.InventoryReconcile, nameof(ReconcileProbeCommand), userId, Guid.CreateVersion7());

        var result = await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task OverrideGrant_IsNotConsumed_WhenTheLicenseGateBlocksTheCommand()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        var grant = Grant(harness, OverrideGrantKind.Override, PermissionCodes.ReturnsCreate, "ProcessReturnCommand", userId, Guid.CreateVersion7());
        harness.License.Set(YourPOS.Application.Abstractions.Licensing.LicenseMode.Restricted);

        var blocked = await harness.Dispatcher.SendAsync(new ProcessReturnCommand(grant.GrantId), Ct);
        blocked.Error!.Code.ShouldBe(ErrorCodes.LicenseRestricted);
        harness.Grants.TryPeek(grant.GrantId, PermissionCodes.ReturnsCreate, userId, "ProcessReturnCommand", out _).ShouldBeTrue();

        harness.License.Set(YourPOS.Application.Abstractions.Licensing.LicenseMode.Full);
        (await harness.Dispatcher.SendAsync(new ProcessReturnCommand(grant.GrantId), Ct)).IsSuccess.ShouldBeTrue();
        harness.Grants.TryPeek(grant.GrantId, PermissionCodes.ReturnsCreate, userId, "ProcessReturnCommand", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task StepUpCommand_HeldPermissionWithoutGrant_ReturnsStepUpRequired_NotAudited()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.UsersManage);

        var result = await harness.Dispatcher.SendAsync(new StepUpProbeCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.StepUpRequired);
        result.Error.Args!["Permission"].ShouldBe(PermissionCodes.UsersManage);
        harness.Audit.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task StepUpCommand_WithOwnStepUpGrant_IsAdmittedOnce()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.UsersManage);
        var grant = Grant(harness, OverrideGrantKind.StepUp, PermissionCodes.UsersManage, nameof(StepUpProbeCommand), userId, userId);

        (await harness.Dispatcher.SendAsync(new StepUpProbeCommand(grant.GrantId), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.SendAsync(new StepUpProbeCommand(grant.GrantId), Ct)).Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
    }

    [Fact]
    public async Task StepUpCommand_OverrideKindGrant_DoesNotSatisfyStepUp()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.UsersManage);
        var grant = Grant(harness, OverrideGrantKind.Override, PermissionCodes.UsersManage, nameof(StepUpProbeCommand), userId, Guid.CreateVersion7());

        (await harness.Dispatcher.SendAsync(new StepUpProbeCommand(grant.GrantId), Ct)).Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
    }

    [Fact]
    public async Task StepUpCommand_WithoutPermission_IsForbidden_EvenWithAGrant()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        var grant = Grant(harness, OverrideGrantKind.StepUp, PermissionCodes.UsersManage, nameof(StepUpProbeCommand), userId, userId);

        var result = await harness.Dispatcher.SendAsync(new StepUpProbeCommand(grant.GrantId), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
        harness.Steps.Steps.ShouldNotContain("Handler");
    }

    [Fact]
    public async Task LockedSession_AdmitsOnlyAllowedWhileLockedAndAnonymousRequests()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate, PermissionCodes.SalesView);
        harness.Session.Lock().ShouldBeTrue();

        var refused = await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct);
        var allowed = await harness.Dispatcher.SendAsync(new LockedAllowedProbeCommand(), Ct);
        var anonymous = await harness.Dispatcher.SendAsync(new AnonymousProbeCommand(), Ct);

        refused.Error!.Code.ShouldBe(ErrorCodes.SessionLocked);
        refused.Error.Category.ShouldBe(ErrorCategory.Forbidden);
        allowed.IsSuccess.ShouldBeTrue();
        anonymous.IsSuccess.ShouldBeTrue();
        harness.Audit.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task MustChangePasswordSession_AdmitsOnlyAllowedBeforePasswordChange()
    {
        await using var harness = PipelineHarness.Create();
        harness.Session.BeginSession(
            new UserSession(Guid.CreateVersion7(), Guid.CreateVersion7(), "temp", new HashSet<string> { PermissionCodes.SalesCreate }),
            mustChangePassword: true);

        (await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct)).Error!.Code.ShouldBe(ErrorCodes.PasswordChangeRequired);
        (await harness.Dispatcher.SendAsync(new PasswordChangeAllowedProbeCommand(), Ct)).IsSuccess.ShouldBeTrue();

        harness.Session.ClearMustChangePassword();
        (await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct)).IsSuccess.ShouldBeTrue();
    }

    private static OverrideGrant Grant(PipelineHarness harness, OverrideGrantKind kind, string permission, string requestName, Guid requester, Guid approver)
    {
        var grant = new OverrideGrant(Guid.CreateVersion7(), kind, permission, requestName, requester, approver, harness.Clock.UtcNow + OverrideGrant.Lifetime);
        harness.Grants.Add(grant);
        return grant;
    }

    [Fact]
    public async Task PermissionDenied_IsThrottledToOnePerUserAndPermissionPerMinute()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn();

        await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);
        await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);
        harness.Audit.Entries.Count.ShouldBe(1);

        harness.Clock.Advance(TimeSpan.FromSeconds(61));
        await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);
        harness.Audit.Entries.Count.ShouldBe(2);
    }

    [Fact]
    public async Task FailingDenialAudit_StillReturnsForbidden()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn();
        harness.Audit.ThrowOnWrite = new InvalidOperationException("db down");

        var result = await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
        harness.Steps.Steps.ShouldNotContain("Handler");
    }

    [Fact]
    public async Task QueryPermission_IsEnforced()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn();

        var result = await harness.Dispatcher.QueryAsync(new OrderedQuery(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task MissingDeclaration_IsAProgrammingError()
    {
        Should.Throw<InvalidOperationException>(() => AuthorizationDeclaration.For(typeof(UndeclaredProbeCommand)));

        await using var harness = PipelineHarness.Create();
        var result = await harness.Dispatcher.SendAsync(new UndeclaredProbeCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Unexpected);
        harness.Logs.Records.ShouldContain(r => r.Exception is InvalidOperationException);
    }
}

[RequiresPermission(PermissionCodes.SalesReceiptReprint)]
public sealed record OverrideProbeCommand(Guid? GrantId = null) : YourPOS.Application.Messaging.ICommand<Unit>, IGrantBearer;

public sealed class OverrideProbeCommandHandler(YourPOS.Application.Messaging.IAuthorizationContext authorization, CorrelationSightings sightings)
    : YourPOS.Application.Messaging.ICommandHandler<OverrideProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(OverrideProbeCommand command, CancellationToken ct)
    {
        sightings.Approvers.Add(authorization.ConsumedOverride?.ApproverUserId);
        return Task.FromResult(Result.Success(Unit.Value));
    }
}

/// <summary>Step-up probe: users.manage + [RequiresStepUp].</summary>
[RequiresPermission(PermissionCodes.UsersManage)]
[RequiresStepUp]
public sealed record StepUpProbeCommand(Guid? GrantId = null) : YourPOS.Application.Messaging.ICommand<Unit>, IGrantBearer;

public sealed class StepUpProbeCommandHandler(StepRecorder steps) : YourPOS.Application.Messaging.ICommandHandler<StepUpProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(StepUpProbeCommand command, CancellationToken ct)
    {
        steps.Record("Handler");
        return Task.FromResult(Result.Success(Unit.Value));
    }
}

/// <summary>Named like the real Restricted-blocked command so the license gate classifies it as blocked.</summary>
[RequiresPermission(PermissionCodes.ReturnsCreate)]
public sealed record ProcessReturnCommand(Guid? GrantId = null) : YourPOS.Application.Messaging.ICommand<Unit>, IGrantBearer;

public sealed class ProcessReturnCommandHandler : YourPOS.Application.Messaging.ICommandHandler<ProcessReturnCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(ProcessReturnCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}

[RequiresAuthenticatedUser]
[AllowedWhileLocked]
public sealed record LockedAllowedProbeCommand : YourPOS.Application.Messaging.ICommand<Unit>;

public sealed class LockedAllowedProbeCommandHandler : YourPOS.Application.Messaging.ICommandHandler<LockedAllowedProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(LockedAllowedProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}

[RequiresAuthenticatedUser]
[AllowedBeforePasswordChange]
public sealed record PasswordChangeAllowedProbeCommand : YourPOS.Application.Messaging.ICommand<Unit>;

public sealed class PasswordChangeAllowedProbeCommandHandler : YourPOS.Application.Messaging.ICommandHandler<PasswordChangeAllowedProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(PasswordChangeAllowedProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}

[AllowAnonymous]
public sealed record AnonymousProbeCommand : YourPOS.Application.Messaging.ICommand<Unit>;

public sealed class AnonymousProbeCommandHandler : YourPOS.Application.Messaging.ICommandHandler<AnonymousProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(AnonymousProbeCommand command, CancellationToken ct) => Task.FromResult(Result.Success(Unit.Value));
}
