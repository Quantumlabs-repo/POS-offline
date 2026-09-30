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
        var grants = harness.Services.GetRequiredService<IOverrideGrantStore>();
        var approver = Guid.CreateVersion7();
        grants.Add(new OverrideGrant(Guid.CreateVersion7(), PermissionCodes.SalesReceiptReprint, userId, approver, harness.Clock.UtcNow.AddSeconds(60)));

        var first = await harness.Dispatcher.SendAsync(new OverrideProbeCommand(), Ct);
        var second = await harness.Dispatcher.SendAsync(new OverrideProbeCommand(), Ct);

        first.IsSuccess.ShouldBeTrue();
        second.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
        harness.Services.GetRequiredService<CorrelationSightings>().Approvers.ShouldBe([approver]);
    }

    [Fact]
    public async Task OverrideGrant_ForAnotherUserOrExpired_IsNotUsed()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.SalesCreate);
        var grants = harness.Services.GetRequiredService<IOverrideGrantStore>();
        grants.Add(new OverrideGrant(Guid.CreateVersion7(), PermissionCodes.ReturnsCreate, Guid.CreateVersion7(), Guid.CreateVersion7(), harness.Clock.UtcNow.AddSeconds(60)));
        grants.Add(new OverrideGrant(Guid.CreateVersion7(), PermissionCodes.ReturnsCreate, userId, Guid.CreateVersion7(), harness.Clock.UtcNow.AddSeconds(60)));
        harness.Clock.Advance(TimeSpan.FromSeconds(61));

        var result = await harness.Dispatcher.SendAsync(new RefundProbeCommand(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.OverrideRequired);
    }

    [Fact]
    public async Task OverrideGrant_DoesNotAdmitNonEligiblePermission()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn();
        harness.Services.GetRequiredService<IOverrideGrantStore>()
            .Add(new OverrideGrant(Guid.CreateVersion7(), PermissionCodes.InventoryReconcile, userId, Guid.CreateVersion7(), harness.Clock.UtcNow.AddSeconds(60)));

        var result = await harness.Dispatcher.SendAsync(new ReconcileProbeCommand(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.Forbidden);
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
public sealed record OverrideProbeCommand : YourPOS.Application.Messaging.ICommand<Unit>;

public sealed class OverrideProbeCommandHandler(YourPOS.Application.Messaging.IAuthorizationContext authorization, CorrelationSightings sightings)
    : YourPOS.Application.Messaging.ICommandHandler<OverrideProbeCommand, Unit>
{
    public Task<Result<Unit>> HandleAsync(OverrideProbeCommand command, CancellationToken ct)
    {
        sightings.Approvers.Add(authorization.ConsumedOverride?.ApproverUserId);
        return Task.FromResult(Result.Success(Unit.Value));
    }
}
