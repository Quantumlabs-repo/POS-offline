using YourPOS.Application.Authorization;
using YourPOS.Application.Security;
using YourPOS.Domain.Identity;
using YourPOS.Presentation.Identity;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Startup;
using YourPOS.Presentation.Tests.TestSupport;
using static YourPOS.Presentation.Tests.Identity.IdentityHarness;

namespace YourPOS.Presentation.Tests.Identity;

/// <summary>Navigation permission filtering with a real session, and the language preference store.</summary>
public sealed class IdentityNavigationTests : IDisposable
{
    private readonly IdentityHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static NavigationDestination Users() => ShellHarness.Dest<UsersViewModel>(WellKnownDestinations.Users, PermissionCodes.UsersManage, NavigationGroup.Administration, 10);

    private static NavigationDestination Roles() => ShellHarness.Dest<RolesViewModel>(WellKnownDestinations.Roles, PermissionCodes.RolesManage, NavigationGroup.Administration, 20);

    [Fact]
    public void TheRail_FollowsTheSignedInUsersPermissions_AndRefreshesOnSignIn()
    {
        var harness = new ShellHarness(Users(), Roles());
        using (harness)
        {
            var rail = harness.CreateRail();
            rail.Items.ShouldBeEmpty();

            harness.SignIn(PermissionCodes.UsersManage);
            rail.Items.Select(item => item.Destination.Id).ShouldBe([WellKnownDestinations.Users]);

            harness.SignIn(PermissionCodes.UsersManage, PermissionCodes.RolesManage);
            rail.Items.Select(item => item.Destination.Id).ShouldBe([WellKnownDestinations.Users, WellKnownDestinations.Roles]);

            harness.Session.EndSession();
            rail.Items.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task ANavigationToAPageTheUserLacksIsRefused_EvenWhenRequestedDirectly()
    {
        using var harness = new ShellHarness(Users(), Roles());
        harness.SignIn(PermissionCodes.UsersManage);

        (await harness.Navigation.NavigateToAsync(Roles(), null, Ct)).ShouldBeFalse();
        harness.Navigation.Current.ShouldBeNull();
    }

    [Fact]
    public void TheDestinationsAreRegisteredInTheAdministrationGroup_WithTheirPermissions()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddIdentityPresentation();

        var destinations = services.Where(d => d.ServiceType == typeof(NavigationDestination)).Select(d => (NavigationDestination)d.ImplementationInstance!).ToList();

        destinations.Select(d => (d.Id, d.RequiredPermission, d.Group)).ShouldBe(
        [
            (WellKnownDestinations.Users, PermissionCodes.UsersManage, NavigationGroup.Administration),
            (WellKnownDestinations.Roles, PermissionCodes.RolesManage, NavigationGroup.Administration),
        ]);
        services.Where(d => d.ServiceType == typeof(IStartupGate)).Select(d => d.ImplementationType).ShouldBe([typeof(FirstRunGate), typeof(LoginGate)]);
        services.Single(d => d.ServiceType == typeof(ILanguagePreferenceStore)).ImplementationType.ShouldBe(typeof(UserLanguagePreferenceStore));
    }

    [Fact]
    public async Task ThePreferenceStore_SavesOnlyForASignedInUser()
    {
        var saved = new List<string>();
        _h.Dispatcher.OnCommand<YourPOS.Application.Identity.Authentication.ChangeOwnLanguageCommand, string>(command =>
        {
            saved.Add(command.Language!);
            return YourPOS.Application.Common.Result.Success(command.Language!);
        });
        var store = new UserLanguagePreferenceStore(_h.Dispatcher, _h.Shell.Session);

        await store.SaveAsync("ar", Ct);
        saved.ShouldBeEmpty();

        _h.Shell.Session.BeginSession(new UserSession(Guid.NewGuid(), Guid.NewGuid(), "alice", new HashSet<string>()) { RoleId = SystemRoles.CashierId });
        await store.SaveAsync("ar", Ct);
        saved.ShouldBe(["ar"]);
    }

    [Fact]
    public void ThePermissionCatalog_HasLabelsForEveryPermissionAndArea_InTheResourceFiles()
    {
        var english = ResourceFiles.English();
        foreach (var definition in PermissionCatalog.All)
        {
            english.ShouldContainKey("Permission." + definition.Code);
            english.ShouldContainKey("PermissionGroup." + definition.Code.Split('.')[0]);
        }
    }
}
