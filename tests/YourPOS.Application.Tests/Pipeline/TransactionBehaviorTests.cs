using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class TransactionBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Success_SavesThenCommits()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);

        (await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct)).IsSuccess.ShouldBeTrue();

        harness.UnitOfWork.Events.ShouldBe(["Begin", "Save", "Commit", "Dispose"]);
    }

    [Fact]
    public async Task Commit_IsNotCancellable_OnceChangesAreSaved()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        (await harness.Dispatcher.SendAsync(new OrderedCommand(), cts.Token)).IsSuccess.ShouldBeTrue();

        harness.UnitOfWork.CommitTokenCanBeCanceled.ShouldBe(false);
    }

    [Fact]
    public async Task FailureResult_RollsBack_WithoutSaving()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);

        var result = await harness.Dispatcher.SendAsync(new OrderedCommand(Outcome.Fail), Ct);

        result.Error.ShouldBe(ProbeErrors.HandlerFailed);
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Rollback", "Dispose"]);
    }

    [Fact]
    public async Task HandlerException_RollsBack_AndIsTranslatedByCorrelation()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);

        var result = await harness.Dispatcher.SendAsync(new OrderedCommand(Outcome.Throw, new InvalidOperationException()), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Unexpected);
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Rollback", "Dispose"]);
    }

    [Fact]
    public async Task SaveChangesException_RollsBack_WithoutCommit()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);
        harness.UnitOfWork.ThrowOnSave = new InvalidOperationException("constraint");

        var result = await harness.Dispatcher.SendAsync(new OrderedCommand(), Ct);

        result.IsFailure.ShouldBeTrue();
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Save", "Rollback", "Dispose"]);
    }

    [Fact]
    public async Task NonTransactionalCommand_NeverTouchesTheUnitOfWork()
    {
        await using var harness = PipelineHarness.Create();

        (await harness.Dispatcher.SendAsync(new AnonymousCommand(), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.SendAsync(new AnonymousCommand(Outcome.Fail), Ct)).IsFailure.ShouldBeTrue();

        harness.UnitOfWork.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task CommitsOnFailure_FailingLogin_ReturnsFailure_CounterCommitted_BusinessTransactionRolledBack()
    {
        await using var harness = PipelineHarness.Create();

        var result = await harness.Dispatcher.SendAsync(new LoginCommand("someone"), Ct);

        result.Error.ShouldBe(LoginCommandHandler.InvalidCredentials);
        var write = harness.Counters.Committed.ShouldHaveSingleItem();
        write.CounterKind.ShouldBe("failed_login");
        write.FailureAudit.EventType.ShouldBe("user.login_failed");
        harness.UnitOfWork.Events.ShouldBe(["Begin", "Rollback", "Dispose"]);
    }
}
