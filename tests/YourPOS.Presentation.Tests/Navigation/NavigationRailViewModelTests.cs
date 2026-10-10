using YourPOS.Application.Authorization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Navigation;

public sealed class NavigationRailViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Items_ShowOnlyPermittedDestinations_InGroupThenOrder()
    {
        using var harness = new ShellHarness(
            ShellHarness.Dest<AdminPage>("admin", PermissionCodes.SettingsDeviceManage, NavigationGroup.Administration, 1),
            ShellHarness.Dest<OtherPage>("second", null, NavigationGroup.Operations, 20),
            ShellHarness.Dest<CounterPage>("first", null, NavigationGroup.Operations, 10),
            ShellHarness.Dest<DashboardPage>("hidden", PermissionCodes.InventoryAdjust, NavigationGroup.Operations, 5));
        harness.SignIn(PermissionCodes.SettingsDeviceManage);
        using var rail = harness.CreateRail();

        rail.Items.Select(item => item.Destination.Id).ShouldBe(["first", "second", "admin"]);
        rail.Items.Select(item => item.StartsGroup).ShouldBe([false, false, true]);
    }

    [Fact]
    public void Items_RefreshWhenTheSessionChanges()
    {
        using var harness = new ShellHarness();
        using var rail = harness.CreateRail();
        rail.Items.Select(item => item.Destination.Id).ShouldBe(["counter"]);

        harness.SignIn(PermissionCodes.ProductsView, PermissionCodes.SettingsDeviceManage);

        rail.Items.Select(item => item.Destination.Id).ShouldBe(["counter", "other", "admin"]);
        harness.Session.EndSession();
        rail.Items.Select(item => item.Destination.Id).ShouldBe(["counter"]);
    }

    [Fact]
    public void DebugOnlyDestinations_AreShownOnlyInDebugBuilds()
    {
        using var harness = new ShellHarness(
            ShellHarness.Dest<CounterPage>("counter"),
            ShellHarness.Dest<DebugPage>("debug", debugOnly: true, order: 5));
        using var rail = harness.CreateRail();

        rail.Items.Any(item => item.Destination.Id == "debug").ShouldBe(NavigationRailViewModel.IncludesDebugDestinations);
    }

    [Fact]
    public async Task SelectedItem_FollowsNavigation()
    {
        using var harness = new ShellHarness();
        harness.SignIn(PermissionCodes.ProductsView);
        using var rail = harness.CreateRail();

        await harness.Navigation.NavigateToAsync<OtherPage>(ct: Ct);

        rail.SelectedItem!.Destination.Id.ShouldBe("other");
    }

    [Fact]
    public async Task SelectingAnItem_Navigates()
    {
        using var harness = new ShellHarness();
        harness.SignIn(PermissionCodes.ProductsView);
        using var rail = harness.CreateRail();

        rail.SelectedItem = rail.Items[1];
        await Task.Yield();

        harness.Navigation.CurrentDestination!.Id.ShouldBe("other");
    }

    [Fact]
    public async Task ActivateByIndex_CountsVisibleItemsTopDown()
    {
        using var harness = new ShellHarness();
        harness.SignIn(PermissionCodes.SettingsDeviceManage);
        using var rail = harness.CreateRail();

        (await rail.ActivateByIndexAsync(1, Ct)).ShouldBeTrue();

        harness.Navigation.CurrentDestination!.Id.ShouldBe("admin");
        (await rail.ActivateByIndexAsync(5, Ct)).ShouldBeFalse();
        (await rail.ActivateByIndexAsync(-1, Ct)).ShouldBeFalse();
    }
}
