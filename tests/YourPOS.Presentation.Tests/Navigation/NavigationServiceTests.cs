using YourPOS.Application.Authorization;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Navigation;

public sealed class NavigationServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Navigate_ResolvesAFreshViewModelEachTime_AndRaisesNavigated()
    {
        using var harness = new ShellHarness();
        var raised = 0;
        harness.Navigation.Navigated += (_, _) => raised++;

        (await harness.Navigation.NavigateToAsync<CounterPage>(ct: Ct)).ShouldBeTrue();
        var first = harness.Navigation.Current.ShouldBeOfType<CounterPage>();
        (await harness.Navigation.NavigateToAsync<CounterPage>(ct: Ct)).ShouldBeTrue();

        harness.Navigation.Current.ShouldNotBeSameAs(first);
        harness.Navigation.CurrentDestination!.Id.ShouldBe("counter");
        raised.ShouldBe(2);
    }

    [Fact]
    public async Task Navigate_RunsLifecycleInOrder_AndPassesTheParameter()
    {
        using var harness = new ShellHarness();
        await harness.Navigation.NavigateToAsync<CounterPage>("p1", ct: Ct);
        harness.SignIn(PermissionCodes.ProductsView);

        await harness.Navigation.NavigateToAsync<OtherPage>(ct: Ct);

        harness.Log.ShouldBe(["Counter.NavigatedTo", "Counter.NavigatingFrom", "Counter.NavigatedFrom", "Counter.Disposed", "Other.NavigatedTo"]);
    }

    [Fact]
    public async Task Navigate_ParameterReachesTheNewPage()
    {
        using var harness = new ShellHarness();

        await harness.Navigation.NavigateToAsync<CounterPage>("p1", ct: Ct);

        harness.Navigation.Current.ShouldBeOfType<CounterPage>().Parameter.ShouldBe("p1");
    }

    [Fact]
    public async Task Navigate_AVetoKeepsTheCurrentPage()
    {
        using var harness = new ShellHarness();
        harness.SignIn(PermissionCodes.ProductsView);
        await harness.Navigation.NavigateToAsync<CounterPage>(ct: Ct);
        var counter = harness.Navigation.Current.ShouldBeOfType<CounterPage>();
        counter.Veto = true;

        var moved = await harness.Navigation.NavigateToAsync<OtherPage>(ct: Ct);

        moved.ShouldBeFalse();
        harness.Navigation.Current.ShouldBeSameAs(counter);
        harness.Log.ShouldNotContain("Counter.Disposed");
    }

    [Fact]
    public async Task Navigate_RefusesADestinationTheUserMayNotOpen()
    {
        using var harness = new ShellHarness();
        harness.SignIn(PermissionCodes.SalesCreate);

        (await harness.Navigation.NavigateToAsync<OtherPage>(ct: Ct)).ShouldBeFalse();

        harness.Navigation.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Navigate_UnknownViewModelType_IsRefused()
        => (await new ShellHarness().Navigation.NavigateToAsync<string>(ct: Ct)).ShouldBeFalse();

    [Fact]
    public async Task Reset_LeavesThePage_HonoringAVetoUnlessForced()
    {
        using var harness = new ShellHarness();
        await harness.Navigation.NavigateToAsync<CounterPage>(ct: Ct);
        harness.Navigation.Current.ShouldBeOfType<CounterPage>().Veto = true;

        (await harness.Navigation.ResetAsync(ct: Ct)).ShouldBeFalse();
        harness.Navigation.Current.ShouldNotBeNull();

        (await harness.Navigation.ResetAsync(force: true, ct: Ct)).ShouldBeTrue();
        harness.Navigation.Current.ShouldBeNull();
        harness.Navigation.CurrentDestination.ShouldBeNull();
        harness.Log.ShouldContain("Counter.Disposed");
    }

    [Fact]
    public void IsPermitted_NullPermission_IsOpenToEveryone()
    {
        using var harness = new ShellHarness();

        harness.Navigation.IsPermitted(harness.Destinations[0]).ShouldBeTrue();
        harness.Navigation.IsPermitted(harness.Destinations[1]).ShouldBeFalse();
        harness.SignIn(PermissionCodes.ProductsView);
        harness.Navigation.IsPermitted(harness.Destinations[1]).ShouldBeTrue();
    }
}
