using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Licensing;
using YourPOS.Application.Tests.Fakes;

namespace YourPOS.Application.Tests.Pipeline;

public sealed class LicensePolicyBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(LicenseMode.Restricted, LicenseReason.Expired)]
    [InlineData(LicenseMode.Invalid, LicenseReason.BadSignature)]
    public async Task BlockedCommand_InRestrictedOrInvalid_ReturnsLicenseRestricted(LicenseMode mode, LicenseReason reason)
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);
        harness.License.Set(mode, reason);

        var result = await harness.Dispatcher.SendAsync(new CompleteSaleCommand(), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.LicenseRestricted);
        result.Error.Code.ShouldBe(ErrorCodes.LicenseRestricted);
        result.Error.Args!["Mode"].ShouldBe(mode);
        result.Error.Args["Reason"].ShouldBe(reason);
        harness.Steps.Steps.ShouldNotContain("Handler");
        harness.UnitOfWork.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task AllowedCommand_InRestricted_Runs()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.BackupCreate);
        harness.License.Set(LicenseMode.Restricted, LicenseReason.Expired);

        (await harness.Dispatcher.SendAsync(new CreateBackupCommand(), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task UnclassifiedCommand_InRestricted_IsBlocked()
    {
        await using var harness = PipelineHarness.Create();
        harness.License.Set(LicenseMode.Restricted, LicenseReason.Expired);

        var result = await harness.Dispatcher.SendAsync(new AnonymousCommand(), Ct);

        result.Error!.Code.ShouldBe(ErrorCodes.LicenseRestricted);
    }

    [Theory]
    [InlineData(LicenseMode.Full)]
    [InlineData(LicenseMode.Warning)]
    [InlineData(LicenseMode.Grace)]
    public async Task BlockedCommand_InNonRestrictedModes_Runs(LicenseMode mode)
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesCreate);
        harness.License.Set(mode);

        (await harness.Dispatcher.SendAsync(new CompleteSaleCommand(), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Queries_AreNeverGated()
    {
        await using var harness = PipelineHarness.Create();
        harness.SignIn(PermissionCodes.SalesView);
        harness.License.Set(LicenseMode.Invalid, LicenseReason.NoLicense);
        var readsBefore = harness.License.Reads;

        (await harness.Dispatcher.QueryAsync(new OrderedQuery(), Ct)).IsSuccess.ShouldBeTrue();
        (await harness.Dispatcher.QueryAsync(new AnonymousQuery(), Ct)).IsSuccess.ShouldBeTrue();
        harness.License.Reads.ShouldBe(readsBefore);
    }

    [Fact]
    public void Policy_ClassifiesByTypeName_AndBlocksUnknownCommands()
    {
        RestrictedModePolicy.Classify(typeof(CompleteSaleCommand)).ShouldBe(RestrictedModeClassification.BlockedInRestricted);
        RestrictedModePolicy.Classify(typeof(CreateBackupCommand)).ShouldBe(RestrictedModeClassification.AllowedInRestricted);
        RestrictedModePolicy.Classify(typeof(LoginCommand)).ShouldBe(RestrictedModeClassification.AllowedInRestricted);
        RestrictedModePolicy.Classify(typeof(AnonymousCommand)).ShouldBe(RestrictedModeClassification.BlockedInRestricted);
        RestrictedModePolicy.Table["RequestOverrideCommand"].ShouldBe(RestrictedModeClassification.AllowedInRestricted);
        RestrictedModePolicy.Table["RestoreBackupCommand"].ShouldBe(RestrictedModeClassification.BlockedInRestricted);
    }
}
