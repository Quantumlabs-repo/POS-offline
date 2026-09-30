using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Security;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class SystemPrincipalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Runner_AdmitsSystemOperationCommand_WithNobodySignedIn()
    {
        await using var harness = PipelineHarness.Create();
        var runner = harness.Services.GetRequiredService<SystemOperationRunner>();

        (await runner.RunAsync(new CreateBackupCommand(), Ct)).IsSuccess.ShouldBeTrue();
        harness.Steps.Steps.ShouldContain("Handler");
    }

    [Fact]
    public async Task Runner_SystemOperationCommand_StillPassesTheLicenseGate_AndIsAllowedInRestricted()
    {
        await using var harness = PipelineHarness.Create();
        harness.License.Set(LicenseMode.Invalid, LicenseReason.NoLicense);
        var runner = harness.Services.GetRequiredService<SystemOperationRunner>();

        (await runner.RunAsync(new CreateBackupCommand(), Ct)).IsSuccess.ShouldBeTrue();
        harness.License.Reads.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Runner_PermissionCommandWithoutSystemOperation_IsForbidden_EvenWhenTheSignedInUserHoldsIt()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);
        var runner = harness.Services.GetRequiredService<SystemOperationRunner>();

        var result = await runner.RunAsync(new OrderedCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        result.Error.Code.ShouldBe(ErrorCodes.SystemPrincipalNotAllowed);
        harness.Steps.Steps.ShouldNotContain("Handler");
        var audit = harness.Audit.Entries.ShouldHaveSingleItem();
        audit.EventType.ShouldBe("permission.denied");
        audit.Metadata["actor"].ShouldBe("system");
    }

    [Theory]
    [InlineData(typeof(AnonymousCommand))]
    [InlineData(typeof(AuthenticatedCommand))]
    [InlineData(typeof(LoginCommand))]
    public async Task Runner_NonSystemCommands_AreForbidden(Type commandType)
    {
        await using var harness = PipelineHarness.Create();
        var runner = harness.Services.GetRequiredService<SystemOperationRunner>();
        var command = commandType == typeof(LoginCommand)
            ? new LoginCommand("x")
            : (Messaging.ICommand<Unit>)Activator.CreateInstance(commandType, Outcome.Succeed, null)!;

        var result = await runner.RunAsync(command, Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.SystemPrincipalNotAllowed);
        harness.Steps.Steps.ShouldNotContain("Handler");
    }

    [Fact]
    public async Task SystemPrincipal_CannotRunQueries()
    {
        await using var harness = PipelineHarness.Create();

        Common.Result<Unit> result;
        using (SystemPrincipalScope.Enter(new SystemPrincipal(PermissionCodes.BackupCreate)))
        {
            result = await harness.Dispatcher.QueryAsync(new AnonymousQuery(), Ct);
        }

        result.Error!.Code.ShouldBe(ErrorCodes.SystemPrincipalNotAllowed);
    }

    [Fact]
    public async Task SystemPrincipal_IsAdmittedOnlyForThePermissionItWasCreatedFor()
    {
        await using var harness = PipelineHarness.Create();

        Common.Result<Unit> result;
        using (SystemPrincipalScope.Enter(new SystemPrincipal(PermissionCodes.BackupRestore)))
        {
            result = await harness.Dispatcher.SendAsync(new CreateBackupCommand(), Ct);
        }

        result.Error!.Code.ShouldBe(ErrorCodes.SystemPrincipalNotAllowed);
        harness.Steps.Steps.ShouldNotContain("Handler");
    }

    [Fact]
    public async Task Runner_RestoresTheUserSessionAfterTheCall()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.BackupCreate);
        var runner = harness.Services.GetRequiredService<SystemOperationRunner>();
        var currentUser = harness.Services.GetRequiredService<ICurrentUser>();

        await runner.RunAsync(new CreateBackupCommand(), Ct);

        currentUser.IsSystem.ShouldBeFalse();
        currentUser.UserId.ShouldBe(userId);
    }

    [Fact]
    public async Task SystemPrincipal_DoesNotLeakIntoWorkThatOutlivesTheRun()
    {
        await using var harness = PipelineHarness.Create();
        var userId = harness.SignIn(PermissionCodes.BackupCreate);
        var currentUser = harness.Services.GetRequiredService<ICurrentUser>();
        var runEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<(bool IsSystem, Guid? UserId)>? detached = null;

        using (SystemPrincipalScope.Enter(new SystemPrincipal(PermissionCodes.BackupCreate)))
        {
            currentUser.IsSystem.ShouldBeTrue();

            // Captures the execution context while the system principal is active, then runs after the scope ended.
            detached = Task.Run(async () =>
            {
                await runEnded.Task;
                return (currentUser.IsSystem, currentUser.UserId);
            });
        }

        runEnded.SetResult();
        var observed = await detached;

        observed.IsSystem.ShouldBeFalse();
        observed.UserId.ShouldBe(userId);
    }

    [Fact]
    public void SystemPrincipal_HoldsOnlyItsCommandsPermission_AndHasNoIdentity()
    {
        var principal = new SystemPrincipal(PermissionCodes.BackupCreate);

        principal.IsSystem.ShouldBeTrue();
        principal.IsAuthenticated.ShouldBeFalse();
        principal.UserId.ShouldBeNull();
        principal.SessionId.ShouldBeNull();
        principal.Has(PermissionCodes.BackupCreate).ShouldBeTrue();
        principal.Has(PermissionCodes.BackupRestore).ShouldBeFalse();
    }

    [Fact]
    public void SystemPrincipal_IsNotConstructibleOutsideApplication()
    {
        typeof(SystemPrincipal).IsPublic.ShouldBeFalse();
        typeof(SystemPrincipal).IsVisible.ShouldBeFalse();
        typeof(SystemOperationRunner).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
        typeof(UserSessionContext).GetMethods().ShouldNotContain(m => m.ReturnType == typeof(SystemPrincipal));
    }
}
