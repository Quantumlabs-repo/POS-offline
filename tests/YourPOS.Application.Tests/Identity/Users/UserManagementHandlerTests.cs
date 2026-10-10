using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Tests.Fakes;
using YourPOS.Application.Tests.Fakes.Identity;
using YourPOS.Domain.Identity;
using YourPOS.Application.Abstractions.Licensing;
using static YourPOS.Application.Tests.Identity.Authentication.AuthenticationTestKit;

namespace YourPOS.Application.Tests.Identity.Users;

/// <summary>User management through the real pipeline (permission, step-up, license, transaction) over the fakes.</summary>
public sealed class UserManagementHandlerTests
{
    private const string Temp = "temporary violet meadow";

    private static async Task<(PipelineHarness Harness, User Actor)> OwnerAsync()
    {
        var harness = PipelineHarness.Create();
        var owner = await harness.SignInAsAsync("owner", SystemRoles.OwnerId);
        return (harness, owner);
    }

    private static async Task<Result<Guid>> CreateAsync(PipelineHarness harness, string actor, string username, Guid roleId, string password = Temp, string? language = null)
    {
        var grant = await harness.StepUpAsync(actor, PermissionCodes.UsersManage, nameof(CreateUserCommand));
        return await harness.Dispatcher.SendAsync(new CreateUserCommand(username, "Display " + username, roleId, Secret(password), language, grant), Ct);
    }

    [Fact]
    public async Task Create_RequiresStepUp_ThenCreatesUserWithTemporaryPassword_AndAudits()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;

        var withoutGrant = await harness.Dispatcher.SendAsync(
            new CreateUserCommand("amal", "Amal", SystemRoles.CashierId, Secret(Temp), null), Ct);
        var created = await CreateAsync(harness, "owner", "Amal", SystemRoles.CashierId, language: "ar");

        withoutGrant.Error!.Code.ShouldBe(ErrorCodes.StepUpRequired);
        created.IsSuccess.ShouldBeTrue();
        var user = harness.Identity.Users.Single(u => u.Id == created.Value);
        user.Username.Value.ShouldBe("Amal"); // stored as entered, unique case-insensitively
        user.MustChangePassword.ShouldBeTrue();
        user.PreferredLanguage.ShouldBe("ar");
        user.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Temp));
        var entry = harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.UserCreated);
        entry.EntityId.ShouldBe(user.Id.ToString());
        harness.SerializedAudit().ShouldNotContain(Temp);
        harness.Events().ShouldContain("Commit");
    }

    [Fact]
    public async Task Create_DuplicateUsername_IsConflict_AndRollsBack()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        harness.Identity.Seed("amal", SystemRoles.CashierId);

        var result = await CreateAsync(harness, "owner", "AMAL", SystemRoles.CashierId);

        result.Error!.Category.ShouldBe(ErrorCategory.Conflict);
        result.Error.Code.ShouldBe(IdentityErrorCodes.DuplicateUsername);
        harness.Events().ShouldContain("Rollback");
        harness.AuditTrail.Staged.ShouldNotContain(e => e.EventType == IdentityAuditEvents.UserCreated);
    }

    [Theory]
    [InlineData("ab", "Name", IdentityErrorCodes.InvalidUsername, "Username")]
    [InlineData("amal", " ", IdentityErrorCodes.InvalidDisplayName, "DisplayName")]
    public async Task Create_InvalidFields_AreValidationErrors(string username, string displayName, string code, string field)
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var grant = await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(CreateUserCommand));

        var result = await harness.Dispatcher.SendAsync(
            new CreateUserCommand(username, displayName, SystemRoles.CashierId, Secret(Temp), null, grant), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors![field].ShouldContain(code);
    }

    [Theory]
    [InlineData("password1", IdentityErrorCodes.PasswordTooCommon)]
    [InlineData("amal-rocks-2024", IdentityErrorCodes.PasswordContainsUsername)]
    [InlineData("short", IdentityErrorCodes.PasswordTooShort)]
    public async Task Create_TemporaryPasswordMustSatisfyThePolicy(string password, string code)
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;

        var result = await CreateAsync(harness, "owner", "amal", SystemRoles.CashierId, password);

        result.Error!.Category.ShouldBe(ErrorCategory.Validation);
        result.Error.FieldErrors![nameof(CreateUserCommand.TemporaryPassword)].ShouldContain(code);
    }

    [Fact]
    public async Task Manager_CanCreateCashier_ButNotManager_OrOwner()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("boss", SystemRoles.ManagerId);

        var cashier = await CreateAsync(harness, "boss", "cash1", SystemRoles.CashierId);
        var manager = await CreateAsync(harness, "boss", "mgr2", SystemRoles.ManagerId);
        var owner = await CreateAsync(harness, "boss", "own2", SystemRoles.OwnerId);

        cashier.IsSuccess.ShouldBeTrue();
        manager.Error!.Code.ShouldBe(IdentityErrorCodes.HierarchyViolation);
        owner.Error!.Code.ShouldBe(IdentityErrorCodes.HierarchyViolation);
    }

    [Fact]
    public async Task Cashier_IsForbidden_AndTheDenialIsAudited()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("kim", SystemRoles.CashierId);

        var result = await harness.Dispatcher.QueryAsync(new ListUsersQuery(), Ct);
        var disable = await harness.Dispatcher.SendAsync(new DisableUserCommand(Guid.NewGuid()), Ct);

        result.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        disable.Error!.Category.ShouldBe(ErrorCategory.Forbidden);
        harness.Audit.Entries.ShouldContain(e => e.EventType == IdentityAuditEvents.PermissionDenied);
    }

    [Fact]
    public async Task Disable_ThenEnable_TogglesTheAccount_AndAuditsBoth()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);

        var disabled = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var again = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var enabled = await harness.Dispatcher.SendAsync(
            new EnableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(EnableUserCommand))), Ct);
        var enabledAgain = await harness.Dispatcher.SendAsync(
            new EnableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(EnableUserCommand))), Ct);

        disabled.IsSuccess.ShouldBeTrue();
        again.Error!.Code.ShouldBe(IdentityErrorCodes.UserAlreadyDisabled);
        enabled.IsSuccess.ShouldBeTrue();
        enabledAgain.Error!.Code.ShouldBe(IdentityErrorCodes.UserAlreadyEnabled);
        target.IsActive.ShouldBeTrue();
        harness.AuditTrail.Staged.Select(e => e.EventType).ShouldContain(IdentityAuditEvents.UserDisabled);
        harness.AuditTrail.Staged.Select(e => e.EventType).ShouldContain(IdentityAuditEvents.UserEnabled);
    }

    [Fact]
    public async Task DisabledUser_CannotLogIn()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);
        await harness.Dispatcher.SendAsync(
            new DisableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        await harness.Dispatcher.SendAsync(new LogoutCommand(), Ct);

        var login = await harness.LoginAsync("amal");

        login.Error!.Code.ShouldBe(IdentityErrorCodes.AccountDisabled);
        harness.Session.IsAuthenticated.ShouldBeFalse();
    }

    [Fact]
    public async Task SelfManagement_IsRejected_ForDisableResetUnlock_AndOwnRole()
    {
        var (harness, owner) = await OwnerAsync();
        await using var _h = harness;

        var disable = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(owner.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var reset = await harness.Dispatcher.SendAsync(
            new ResetUserPasswordCommand(owner.Id, Secret(Temp), await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(ResetUserPasswordCommand))), Ct);
        var unlock = await harness.Dispatcher.SendAsync(new UnlockUserCommand(owner.Id), Ct);
        var role = await harness.Dispatcher.SendAsync(
            new UpdateUserCommand(owner.Id, "The Owner", SystemRoles.ManagerId, null, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);

        foreach (var result in new[] { disable, reset, unlock })
        {
            result.Error!.Code.ShouldBe(IdentityErrorCodes.CannotManageSelf);
        }

        role.Error!.Code.ShouldBe(IdentityErrorCodes.CannotManageSelf);
        owner.IsActive.ShouldBeTrue();
        owner.RoleId.ShouldBe(SystemRoles.OwnerId);
    }

    [Fact]
    public async Task LastActiveOwner_CannotBeDisabled_OrDemoted()
    {
        // The pipeline prevents this from the UI (an Owner actor is itself an active Owner), so the rule is the backstop
        // behind the D10 trigger: arrange it by deactivating the actor's stored row after the step-up grants were issued.
        await using var harness = PipelineHarness.Create();
        var actor = await harness.SignInAsAsync("owner", SystemRoles.OwnerId);
        var solo = harness.Identity.Seed("solo", SystemRoles.OwnerId);
        var disableGrant = await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand));
        var updateGrant = await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand));
        actor.Deactivate(harness.Clock.UtcNow);

        var disable = await harness.Dispatcher.SendAsync(new DisableUserCommand(solo.Id, disableGrant), Ct);
        var demote = await harness.Dispatcher.SendAsync(new UpdateUserCommand(solo.Id, "Solo", SystemRoles.ManagerId, null, updateGrant), Ct);

        disable.Error!.Code.ShouldBe(IdentityErrorCodes.LastActiveOwner);
        demote.Error!.Code.ShouldBe(IdentityErrorCodes.LastActiveOwner);
        solo.IsActive.ShouldBeTrue();
        solo.RoleId.ShouldBe(SystemRoles.OwnerId);
    }

    [Fact]
    public async Task AnOwner_CanBeDisabled_WhileAnotherOwnerStaysActive()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("owner", SystemRoles.OwnerId);
        var second = harness.Identity.Seed("second", SystemRoles.OwnerId);

        var disabled = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(second.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);

        disabled.IsSuccess.ShouldBeTrue();
        second.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Manager_CannotManageManagersOrOwners()
    {
        await using var harness = PipelineHarness.Create();
        await harness.SignInAsAsync("boss", SystemRoles.ManagerId);
        var peer = harness.Identity.Seed("peer", SystemRoles.ManagerId);
        var owner = harness.Identity.Seed("owner", SystemRoles.OwnerId);
        var cashier = harness.Identity.Seed("cash", SystemRoles.CashierId);

        var disablePeer = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(peer.Id, await harness.StepUpAsync("boss", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var resetOwner = await harness.Dispatcher.SendAsync(
            new ResetUserPasswordCommand(owner.Id, Secret(Temp), await harness.StepUpAsync("boss", PermissionCodes.UsersManage, nameof(ResetUserPasswordCommand))), Ct);
        var promote = await harness.Dispatcher.SendAsync(
            new UpdateUserCommand(cashier.Id, "Cash", SystemRoles.ManagerId, null, await harness.StepUpAsync("boss", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);
        var disableCashier = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(cashier.Id, await harness.StepUpAsync("boss", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);

        disablePeer.Error!.Code.ShouldBe(IdentityErrorCodes.HierarchyViolation);
        resetOwner.Error!.Code.ShouldBe(IdentityErrorCodes.HierarchyViolation);
        promote.Error!.Code.ShouldBe(IdentityErrorCodes.HierarchyViolation);
        disableCashier.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ResetPassword_SetsTemporaryHash_ForcesChange_ClearsLockout_AndNeverAuditsTheSecret()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);
        target.RecordFailedLogin(harness.Clock.UtcNow.AddMinutes(5), harness.Clock.UtcNow);

        var result = await harness.Dispatcher.SendAsync(
            new ResetUserPasswordCommand(target.Id, Secret(Temp), await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(ResetUserPasswordCommand))), Ct);

        result.IsSuccess.ShouldBeTrue();
        target.PasswordHash.ShouldBe(FakePasswordHasher.HashOf(Temp));
        target.MustChangePassword.ShouldBeTrue();
        target.FailedLoginCount.ShouldBe(0);
        target.LockedUntil.ShouldBeNull();
        harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.UserPasswordReset).EntityId.ShouldBe(target.Id.ToString());
        harness.SerializedAudit().ShouldNotContain(Temp);
        harness.SerializedAudit().ShouldNotContain(FakePasswordHasher.HashOf(Temp));
    }

    [Fact]
    public async Task Unlock_ClearsTheLockout_NeedsNoStepUp_AndRejectsAnAccountThatIsNotLocked()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);

        var notLocked = await harness.Dispatcher.SendAsync(new UnlockUserCommand(target.Id), Ct);
        target.RecordFailedLogin(harness.Clock.UtcNow.AddMinutes(10), harness.Clock.UtcNow);
        var unlocked = await harness.Dispatcher.SendAsync(new UnlockUserCommand(target.Id), Ct);

        notLocked.Error!.Code.ShouldBe(IdentityErrorCodes.UserNotLockedOut);
        unlocked.IsSuccess.ShouldBeTrue();
        target.LockedUntil.ShouldBeNull();
        harness.AuditTrail.Staged.ShouldContain(e => e.EventType == IdentityAuditEvents.UserUnlocked);
    }

    [Fact]
    public async Task Update_ChangesDisplayNameAndRole_WithTwoAuditEvents_AndNothingChangedIsANoOp()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);

        var noOp = await harness.Dispatcher.SendAsync(
            new UpdateUserCommand(target.Id, target.DisplayName, target.RoleId, null, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);
        var auditCountAfterNoOp = harness.AuditTrail.Staged.Count(e => e.EventType is IdentityAuditEvents.UserUpdated or IdentityAuditEvents.UserRoleChanged);
        var changed = await harness.Dispatcher.SendAsync(
            new UpdateUserCommand(target.Id, "Amal K.", SystemRoles.ManagerId, "ar", await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);

        noOp.IsSuccess.ShouldBeTrue();
        auditCountAfterNoOp.ShouldBe(0);
        changed.IsSuccess.ShouldBeTrue();
        target.DisplayName.ShouldBe("Amal K.");
        target.RoleId.ShouldBe(SystemRoles.ManagerId);
        target.PreferredLanguage.ShouldBe("ar");
        var role = harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.UserRoleChanged);
        role.Metadata["oldRoleId"].ShouldBe(SystemRoles.CashierId);
        role.Metadata["newRoleId"].ShouldBe(SystemRoles.ManagerId);
        harness.AuditTrail.Staged.ShouldContain(e => e.EventType == IdentityAuditEvents.UserUpdated);
    }

    [Fact]
    public async Task UnknownUser_IsNotFound()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;

        var get = await harness.Dispatcher.QueryAsync(new GetUserQuery(Guid.NewGuid()), Ct);
        var disable = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(Guid.NewGuid(), await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);

        get.Error!.Category.ShouldBe(ErrorCategory.NotFound);
        disable.Error!.Code.ShouldBe(IdentityErrorCodes.UserNotFound);
    }

    [Fact]
    public async Task Queries_ListUsersAndRoles_WithoutAnySecret()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        harness.Identity.Seed("amal", SystemRoles.CashierId, active: false);

        var all = (await harness.Dispatcher.QueryAsync(new ListUsersQuery(), Ct)).Value;
        var activeOnly = (await harness.Dispatcher.QueryAsync(new ListUsersQuery(IncludeInactive: false), Ct)).Value;
        var roles = (await harness.Dispatcher.QueryAsync(new ListRolesQuery(), Ct)).Value;

        all.Select(u => u.Username).ShouldBe(["amal", "owner"]);
        activeOnly.Select(u => u.Username).ShouldBe(["owner"]);
        roles.Select(r => r.Name).ShouldBe([SystemRoles.OwnerName, SystemRoles.ManagerName, SystemRoles.CashierName]);
        typeof(YourPOS.Application.Abstractions.Identity.UserSummary).GetProperties().Select(p => p.Name)
            .ShouldNotContain(name => name.Contains("Hash", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RolePermissions_OwnerRoleImmutable_ReservedCodesRefused_UnknownRejected_ChangeAudited()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var step = () => harness.StepUpAsync("owner", PermissionCodes.RolesManage, nameof(UpdateRolePermissionsCommand));

        var owner = await harness.Dispatcher.SendAsync(new UpdateRolePermissionsCommand(SystemRoles.OwnerId, [PermissionCodes.SalesCreate], await step()), Ct);
        var reserved = await harness.Dispatcher.SendAsync(
            new UpdateRolePermissionsCommand(SystemRoles.CashierId, [PermissionCodes.LicenseManage], await step()), Ct);
        var unknown = await harness.Dispatcher.SendAsync(new UpdateRolePermissionsCommand(SystemRoles.CashierId, ["nope.nope"], await step()), Ct);
        var missing = await harness.Dispatcher.SendAsync(new UpdateRolePermissionsCommand(Guid.NewGuid(), [], await step()), Ct);
        var ok = await harness.Dispatcher.SendAsync(
            new UpdateRolePermissionsCommand(SystemRoles.CashierId, [PermissionCodes.SalesCreate, PermissionCodes.ProductsView], await step()), Ct);

        owner.Error!.Code.ShouldBe(IdentityErrorCodes.OwnerRolePermissionsImmutable);
        reserved.Error!.Code.ShouldBe(IdentityErrorCodes.OwnerReservedPermission);
        unknown.Error!.FieldErrors!["Permissions"].ShouldContain(IdentityErrorCodes.UnknownPermission);
        missing.Error!.Code.ShouldBe(IdentityErrorCodes.RoleNotFound);
        ok.IsSuccess.ShouldBeTrue();
        harness.Identity.RoleOf(SystemRoles.CashierId).Permissions.Select(p => p.PermissionCode)
            .Order(StringComparer.Ordinal).ShouldBe(new[] { PermissionCodes.ProductsView, PermissionCodes.SalesCreate }.Order(StringComparer.Ordinal));
        harness.AuditTrail.Staged.Single(e => e.EventType == IdentityAuditEvents.RolePermissionsChanged)
            .Metadata["removed"].ShouldNotBeNull();
    }

    [Fact]
    public async Task RestrictedLicense_AllowsDisableResetUnlock_ButBlocksCreateEnableUpdate()
    {
        var (harness, _) = await OwnerAsync();
        await using var _h = harness;
        var target = harness.Identity.Seed("amal", SystemRoles.CashierId);
        var idle = harness.Identity.Seed("idle", SystemRoles.CashierId, active: false);
        harness.License.Set(LicenseMode.Restricted, LicenseReason.Expired);

        var create = await CreateAsync(harness, "owner", "newbie", SystemRoles.CashierId);
        var enable = await harness.Dispatcher.SendAsync(
            new EnableUserCommand(idle.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(EnableUserCommand))), Ct);
        var update = await harness.Dispatcher.SendAsync(
            new UpdateUserCommand(target.Id, "X", target.RoleId, null, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(UpdateUserCommand))), Ct);
        var disable = await harness.Dispatcher.SendAsync(
            new DisableUserCommand(target.Id, await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(DisableUserCommand))), Ct);
        var reset = await harness.Dispatcher.SendAsync(
            new ResetUserPasswordCommand(target.Id, Secret(Temp), await harness.StepUpAsync("owner", PermissionCodes.UsersManage, nameof(ResetUserPasswordCommand))), Ct);

        foreach (var result in new[] { create.Error, enable.Error, update.Error })
        {
            result!.Category.ShouldBe(ErrorCategory.LicenseRestricted);
        }

        disable.IsSuccess.ShouldBeTrue();
        reset.IsSuccess.ShouldBeTrue();
    }
}
