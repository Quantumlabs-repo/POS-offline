using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Shell;

public sealed class ShellViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ShellHarness WithRegister()
        => new(
            ShellHarness.Dest<RegisterPage>("register", PermissionCodes.SalesCreate, NavigationGroup.Operations, 1, ShellMode.Register),
            ShellHarness.Dest<DashboardPage>(WellKnownDestinations.Dashboard, null, NavigationGroup.Operations, 5),
            ShellHarness.Dest<CounterPage>("counter", null, NavigationGroup.Operations, 10),
            ShellHarness.Dest<AdminPage>("admin", PermissionCodes.SettingsDeviceManage, NavigationGroup.Administration, 1));

    [Fact]
    public async Task Landing_IsTheRegister_WhenTheSessionCanSell()
    {
        using var h = WithRegister();
        h.SignIn(PermissionCodes.SalesCreate);
        using var shell = h.CreateShell();

        await shell.EnterAsync(Ct);

        h.Navigation.CurrentDestination!.Id.ShouldBe("register");
        shell.Mode.ShouldBe(ShellMode.Register);
        shell.IsRegisterMode.ShouldBeTrue();
        shell.ShowRail.ShouldBeFalse();
        shell.Content.ShouldBeOfType<RegisterPage>();
    }

    [Fact]
    public async Task Landing_IsTheDashboard_WhenThereIsNoSellingPermission()
    {
        using var h = WithRegister();
        h.SignIn(PermissionCodes.SettingsDeviceManage);
        using var shell = h.CreateShell();

        await shell.EnterAsync(Ct);

        h.Navigation.CurrentDestination!.Id.ShouldBe(WellKnownDestinations.Dashboard);
        shell.ShowRail.ShouldBeTrue();
    }

    [Fact]
    public async Task Landing_FallsBackToTheFirstPermittedRailItem()
    {
        using var h = new ShellHarness(
            ShellHarness.Dest<CounterPage>("late", null, NavigationGroup.Operations, 20),
            ShellHarness.Dest<OtherPage>("early", null, NavigationGroup.Operations, 10));
        using var shell = h.CreateShell();

        await shell.EnterAsync(Ct);

        h.Navigation.CurrentDestination!.Id.ShouldBe("early");
    }

    [Fact]
    public async Task Landing_WithNothingPermitted_ShowsTheNoAccessState()
    {
        using var h = new ShellHarness(ShellHarness.Dest<AdminPage>("admin", PermissionCodes.SettingsDeviceManage));
        h.SignIn(PermissionCodes.SalesView);
        using var shell = h.CreateShell();

        await shell.EnterAsync(Ct);

        var none = shell.Content.ShouldBeOfType<NoAccessViewModel>();
        none.Heading.Key.ShouldBe("Shell.NoAccess.Heading");
        none.Message.Key.ShouldBe("Shell.NoAccess.Message");
        shell.Mode.ShouldBe(ShellMode.BackOffice);
    }

    [Fact]
    public async Task SwitchingBetweenRegisterAndBackOffice_RemembersTheLastBackOfficePage()
    {
        using var h = WithRegister();
        h.SignIn(PermissionCodes.SalesCreate, PermissionCodes.SettingsDeviceManage);
        using var shell = h.CreateShell();
        await shell.EnterAsync(Ct);
        shell.SwitchToRegisterCommand.CanExecute(null).ShouldBeFalse();
        shell.SwitchToBackOfficeCommand.CanExecute(null).ShouldBeTrue();

        await shell.SwitchToBackOfficeCommand.ExecuteAsync(null);
        h.Navigation.CurrentDestination!.Id.ShouldBe(WellKnownDestinations.Dashboard);
        await h.Navigation.NavigateToAsync<AdminPage>(ct: Ct);
        await shell.SwitchToRegisterCommand.ExecuteAsync(null);
        h.Navigation.CurrentDestination!.Id.ShouldBe("register");
        await shell.SwitchToBackOfficeCommand.ExecuteAsync(null);

        h.Navigation.CurrentDestination!.Id.ShouldBe("admin");
        shell.RegisterHeader.CanGoToBackOffice.ShouldBeTrue();
    }

    [Fact]
    public async Task RegisterMode_IsUnavailableWithoutAPermittedRegisterDestination()
    {
        using var h = WithRegister();
        h.SignIn(PermissionCodes.SettingsDeviceManage);
        using var shell = h.CreateShell();
        await shell.EnterAsync(Ct);

        shell.SwitchToRegisterCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task RailShortcut_ActivatesTheNthVisibleItem_InBackOfficeOnly()
    {
        using var h = WithRegister();
        h.SignIn(PermissionCodes.SalesCreate, PermissionCodes.SettingsDeviceManage);
        using var shell = h.CreateShell();
        await shell.EnterAsync(Ct);

        await shell.ActivateRailItemCommand.ExecuteAsync(1);
        h.Navigation.CurrentDestination!.Id.ShouldBe("register");
        shell.Rail.Items.Count.ShouldBe(4);

        await shell.SwitchToBackOfficeCommand.ExecuteAsync(null);
        await shell.ActivateRailItemCommand.ExecuteAsync(3);
        h.Navigation.CurrentDestination!.Id.ShouldBe("admin");
    }

    [Fact]
    public async Task LanguageSwitch_KeepsTheSameViewModelInstance_ItsState_AndTheRailSelection()
    {
        using var h = new ShellHarness();
        h.SignIn(PermissionCodes.ProductsView);
        using var shell = h.CreateShell();
        await h.Navigation.NavigateToAsync<CounterPage>(ct: Ct);
        var page = (CounterPage)h.Navigation.Current!;
        page.Count = 7;
        var navigated = 0;
        h.Navigation.Navigated += (_, _) => navigated++;
        var selected = shell.Rail.SelectedItem;
        h.Status.Post(new StatusMessage(LocalizedText.Of("Status.Hello"), StatusSeverity.Warning));
        var before = h.Localization.Format(shell.StatusBar.Message!.Text);

        await shell.SetLanguageCommand.ExecuteAsync("ar");
        var arabic = h.Localization.Format(shell.StatusBar.Message!.Text);
        await shell.SetLanguageCommand.ExecuteAsync("en");

        h.Navigation.Current.ShouldBeSameAs(page);
        shell.Content.ShouldBeSameAs(page);
        page.Count.ShouldBe(7);
        navigated.ShouldBe(0);
        shell.Rail.SelectedItem.ShouldBeSameAs(selected);
        before.ShouldBe("Hello");
        arabic.ShouldBe("مرحبًا");
        h.Localization.CurrentLanguage.ShouldBe("en");
        h.Preferences.Saved.ShouldBe(["ar", "en"]);
    }

    [Fact]
    public async Task LanguageSwitch_IsRefusedWhileADialogIsOpen_AndTheDialogSurvivesAnAllowedSwitch()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();
        var dialog = h.Dialogs.ConfirmAsync(
            new ConfirmRequest(LocalizedText.Of("T"), LocalizedText.Of("M"), LocalizedText.Of("Y"), LocalizedText.Of("N")), Ct);
        var open = h.DialogHost.Current;

        await shell.SetLanguageCommand.ExecuteAsync("ar");
        h.Localization.CurrentLanguage.ShouldBe("en");
        shell.TopBar.IsLanguageSwitchEnabled.ShouldBeFalse();
        shell.TopBar.SetLanguageCommand.CanExecute("ar").ShouldBeFalse();
        shell.RegisterHeader.IsLanguageSwitchEnabled.ShouldBeFalse();

        h.DialogHost.Current!.Cancel();
        (await dialog).ShouldBeFalse();
        shell.TopBar.IsLanguageSwitchEnabled.ShouldBeTrue();
        await shell.SetLanguageCommand.ExecuteAsync("ar");
        h.Localization.CurrentLanguage.ShouldBe("ar");
        open.ShouldNotBeNull();
    }

    [Fact]
    public async Task ShowShortcuts_OpensTheSheetOnce_ListingOnlyWhatWorksOnThisPc()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();
        shell.ShowShortcutsCommand.CanExecute(null).ShouldBeFalse("Shortcuts are disabled until startup completed and the shell is active.");
        await shell.EnterAsync(Ct);

        await Task.WhenAny(shell.ShowShortcutsCommand.ExecuteAsync(null), Task.Delay(50, Ct));
        var sheet = h.DialogHost.Current.ShouldBeOfType<ShortcutSheetViewModel>();
        await shell.ShowShortcutsCommand.ExecuteAsync(null);

        h.DialogHost.WaitingCount.ShouldBe(0);
        sheet.Groups.Single().Entries.Select(e => e.Keys).ShouldBe(["F1", "Ctrl+R", "Ctrl+B", "Ctrl+L", "Ctrl+1–9", "Esc"]);
        sheet.CloseSheetCommand.Execute(null);
    }

    [Fact]
    public async Task SessionChange_RefreshesTheRailAndTheCommands()
    {
        using var h = WithRegister();
        using var shell = h.CreateShell();
        await shell.EnterAsync(Ct);
        shell.Rail.Items.Select(i => i.Destination.Id).ShouldBe([WellKnownDestinations.Dashboard, "counter"]);

        h.SignIn(PermissionCodes.SalesCreate, PermissionCodes.SettingsDeviceManage);

        shell.Rail.Items.Select(i => i.Destination.Id).ShouldBe(["register", WellKnownDestinations.Dashboard, "counter", "admin"]);
        shell.SwitchToRegisterCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public void Dispose_UnsubscribesFromTheLicenseState()
    {
        using var h = new ShellHarness();
        var shell = h.CreateShell();
        shell.Dispose();

        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Restricted, LicenseReason.Expired));

        shell.LicenseBanner.IsVisible.ShouldBeFalse();
    }
}
