using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Authorization;
using YourPOS.Application.Common;
using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Authentication;
using YourPOS.Application.Identity.Users;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

public sealed class UsersViewModelTests : IDisposable
{
    private readonly IdentityHarness _h = new();
    private readonly List<UserSummary> _users;
    private readonly Guid _selfId;

    public UsersViewModelTests()
    {
        _selfId = Guid.NewGuid();
        _users =
        [
            Summary(_selfId, "owner", "The Owner", SystemRoles.OwnerId),
            Summary(Guid.NewGuid(), "manager", "Mona", SystemRoles.ManagerId),
            Summary(Guid.NewGuid(), "kim", "Kim", SystemRoles.CashierId),
            Summary(Guid.NewGuid(), "old", "Old Cashier", SystemRoles.CashierId, active: false),
        ];
        _h.Dispatcher.OnQuery<ListUsersQuery, IReadOnlyList<UserSummary>>(_ => Result.Success<IReadOnlyList<UserSummary>>(_users));
        _h.Dispatcher.OnQuery<ListRolesQuery, IReadOnlyList<RoleSummary>>(_ => Result.Success<IReadOnlyList<RoleSummary>>(
        [
            new(SystemRoles.OwnerId, "Owner", true, []),
            new(SystemRoles.ManagerId, "Manager", true, []),
            new(SystemRoles.CashierId, "Cashier", true, []),
        ]));
    }

    public void Dispose() => _h.Dispose();

    private static UserSummary Summary(Guid id, string username, string name, Guid role, bool active = true)
        => new(id, username, name, role, active, null, false, 0, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    private void SignInAs(Guid roleId, Guid? userId = null)
    {
        if (_h.Shell.Session.Session is not null)
        {
            _h.Shell.Session.EndSession();
        }

        _h.Shell.Session.BeginSession(new UserSession(Guid.NewGuid(), userId ?? _selfId, "owner", new HashSet<string>([PermissionCodes.UsersManage])) { RoleId = roleId });
    }

    private UsersViewModel Create() => new(
        _h.Dispatcher, _h.Shell.Dialogs, _h.Errors, _h.Shell.Status, _h.Shell.Session, _h.Shell.Time, TestLog.For<UsersViewModel>());

    [Fact]
    public async Task Load_ListsUsers_AndFlagsWhatTheSignedInOwnerMayManage()
    {
        SignInAs(SystemRoles.OwnerId);
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Rows.Select(row => row.Username).ShouldBe(["owner", "manager", "kim", "old"]);
        vm.Rows.Single(row => row.Username == "owner").CanManage.ShouldBeFalse(); // oneself
        vm.Rows.Single(row => row.Username == "manager").CanManage.ShouldBeTrue();
        vm.Rows.Single(row => row.Username == "old").CanEnable.ShouldBeTrue();
        vm.Rows.Single(row => row.Username == "kim").CanDisable.ShouldBeTrue();
        vm.HasLoaded.ShouldBeTrue();
        vm.IsLoading.ShouldBeFalse();
    }

    [Fact]
    public async Task AManager_CanOnlyManageCashiers()
    {
        SignInAs(SystemRoles.ManagerId, _users[1].Id);
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.Rows.Where(row => row.CanManage).Select(row => row.Username).ShouldBe(["kim", "old"]);
    }

    [Fact]
    public async Task Search_And_ShowDisabled_FilterTheRows_WithoutReloading()
    {
        SignInAs(SystemRoles.OwnerId);
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        var queries = _h.Dispatcher.Queries.Count;

        vm.ShowDisabled = false;
        vm.Rows.Select(row => row.Username).ShouldBe(["owner", "manager", "kim"]);
        vm.SearchText = "MON";
        vm.Rows.Select(row => row.Username).ShouldBe(["manager"]);
        vm.SearchText = "zzz";
        vm.HasNoMatches.ShouldBeTrue();

        _h.Dispatcher.Queries.Count.ShouldBe(queries);
    }

    [Fact]
    public async Task ALoadFailure_ShowsAnErrorState_WithRetry()
    {
        SignInAs(SystemRoles.OwnerId);
        _h.Dispatcher.OnQuery<ListUsersQuery, IReadOnlyList<UserSummary>>(_ => Failure("Database.Unavailable", ErrorCategory.BusinessRule));
        var vm = Create();

        await vm.OnNavigatedToAsync(null, Ct);

        vm.HasLoadError.ShouldBeTrue();
        vm.Rows.ShouldBeEmpty();
        vm.IsLoading.ShouldBeFalse();
    }

    [Fact]
    public async Task Disable_AsksForThePassword_ObtainsAStepUpGrant_AndDisables()
    {
        SignInAs(SystemRoles.OwnerId);
        var grantId = Guid.NewGuid();
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Result.Success(new OverrideGrantIssued(grantId, OverrideGrantKind.StepUp, DateTimeOffset.UnixEpoch)));
        _h.Dispatcher.OnCommand<DisableUserCommand, Unit>(_ => Result.Success(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows.Single(row => row.Username == "kim");

        var action = vm.ToggleActiveCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmWithPasswordDialogViewModel>();
        dialog.IsDestructive.ShouldBeTrue();
        dialog.StepUpPassword = Secret("owner passphrase");
        await dialog.ConfirmCommand.ExecuteAsync(null);
        await action;

        var request = _h.Dispatcher.Commands.OfType<RequestOverrideCommand>().Single();
        request.Permission.ShouldBe(PermissionCodes.UsersManage);
        request.RequestName.ShouldBe(nameof(DisableUserCommand));
        request.ApproverUsername.ShouldBe("owner");
        _h.Dispatcher.Commands.OfType<DisableUserCommand>().Single().GrantId.ShouldBe(grantId);
        dialog.StepUpPassword.ShouldBeNull();
        _h.Shell.DialogHost.IsDialogOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task WrongStepUpPassword_StaysInTheDialog_AndRunsNothing()
    {
        SignInAs(SystemRoles.OwnerId);
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(_ => Failure(IdentityErrorCodes.OverrideInvalidCredentials));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows.Single(row => row.Username == "kim");

        var action = vm.ToggleActiveCommand.ExecuteAsync(null);
        var dialog = _h.Shell.DialogHost.Current.ShouldBeOfType<ConfirmWithPasswordDialogViewModel>();
        await dialog.ConfirmCommand.ExecuteAsync(null);
        dialog.StepUpPasswordError!.Key.ShouldBe("StepUp.Password.Required");
        dialog.StepUpPassword = Secret("nope nope nope");
        await dialog.ConfirmCommand.ExecuteAsync(null);

        dialog.StepUpPasswordError!.Key.ShouldBe("Error." + IdentityErrorCodes.OverrideInvalidCredentials);
        _h.Dispatcher.Commands.OfType<DisableUserCommand>().ShouldBeEmpty();
        _h.Shell.DialogHost.IsDialogOpen.ShouldBeTrue();
        dialog.Cancel();
        await action;
    }

    [Fact]
    public async Task TheEditor_OffersOnlyCashier_ToAManager_AndLocksTheOwnRole()
    {
        SignInAs(SystemRoles.ManagerId, _users[1].Id);
        var roles = new List<RoleSummary>
        {
            new(SystemRoles.OwnerId, "Owner", true, []),
            new(SystemRoles.ManagerId, "Manager", true, []),
            new(SystemRoles.CashierId, "Cashier", true, []),
        };

        var create = new UserEditorDialogViewModel(null, roles, _h.Dispatcher, _h.Errors, _h.Shell.Session);
        var editSelf = new UserEditorDialogViewModel(_users[1], roles, _h.Dispatcher, _h.Errors, _h.Shell.Session);

        create.Roles.Select(role => role.Id).ShouldBe([SystemRoles.CashierId]);
        create.SelectedRole!.Id.ShouldBe(SystemRoles.CashierId);
        editSelf.CanChangeRole.ShouldBeFalse();
        editSelf.IsEdit.ShouldBeTrue();
    }

    [Fact]
    public async Task CreatingAUser_SendsTheCommand_WithAGrant_AndMapsDuplicateUsernameToTheField()
    {
        SignInAs(SystemRoles.OwnerId);
        _h.Dispatcher.OnCommand<RequestOverrideCommand, OverrideGrantIssued>(
            _ => Result.Success(new OverrideGrantIssued(Guid.NewGuid(), OverrideGrantKind.StepUp, DateTimeOffset.UnixEpoch)));
        var duplicate = true;
        _h.Dispatcher.OnCommand<CreateUserCommand, Guid>(_ => duplicate
            ? Error.Create(ErrorCategory.Conflict, IdentityErrorCodes.DuplicateUsername)
            : Result.Success(Guid.NewGuid()));
        var roles = (await _h.Dispatcher.QueryAsync(new ListRolesQuery(), Ct)).Value;
        var dialog = new UserEditorDialogViewModel(null, roles, _h.Dispatcher, _h.Errors, _h.Shell.Session)
        {
            Username = "kim",
            DisplayName = "Kim",
            TemporaryPassword = Secret("temporary violet meadow"),
            ConfirmPassword = Secret("temporary violet meadow"),
            StepUpPassword = Secret("owner passphrase"),
        };

        await dialog.SubmitCommand.ExecuteAsync(null);
        dialog.UsernameError!.Key.ShouldBe("Error." + IdentityErrorCodes.DuplicateUsername);
        dialog.Error.ShouldBeNull();

        duplicate = false;
        dialog.TemporaryPassword = Secret("temporary violet meadow");
        dialog.ConfirmPassword = Secret("temporary violet meadow");
        dialog.StepUpPassword = Secret("owner passphrase");
        await dialog.SubmitCommand.ExecuteAsync(null);

        (await dialog.Result.WaitAsync(Ct)).ShouldBeTrue();
        _h.Dispatcher.Commands.OfType<CreateUserCommand>().Last().RoleId.ShouldBe(SystemRoles.CashierId);
        dialog.TemporaryPassword.ShouldBeNull();
    }

    [Fact]
    public async Task Unlock_NeedsNoPassword_AndPostsAStatusMessage()
    {
        SignInAs(SystemRoles.OwnerId);
        _users[2] = _users[2] with { FailedLoginCount = 5, LockedUntil = _h.Shell.Time.GetUtcNow().AddMinutes(5) };
        _h.Dispatcher.OnCommand<UnlockUserCommand, Unit>(_ => Result.Success(Unit.Value));
        var vm = Create();
        await vm.OnNavigatedToAsync(null, Ct);
        vm.Selected = vm.Rows.Single(row => row.Username == "kim");

        vm.Selected.CanUnlock.ShouldBeTrue();
        vm.Selected.Status.Key.ShouldBe("Users.Status.Locked");
        await vm.UnlockCommand.ExecuteAsync(null);

        _h.Dispatcher.Commands.OfType<UnlockUserCommand>().Single().UserId.ShouldBe(_users[2].Id);
        _h.Shell.Status.Current!.Text.Key.ShouldBe("Users.Done.Unlocked");
    }
}
