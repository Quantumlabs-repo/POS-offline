using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Shell;

/// <summary>Top bar, Register header and status bar: what they show and when they hide.</summary>
public sealed class ChromeViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TopBar_ShowsTheBreadcrumb_ThePageDetail_TheUserAndTheLanguages()
    {
        using var h = new ShellHarness();
        h.SignIn();
        using var shell = h.CreateShell();
        await h.Navigation.NavigateToAsync<CounterPage>(ct: Ct);

        shell.TopBar.Breadcrumb!.Key.ShouldBe("Nav.counter");
        shell.TopBar.BreadcrumbDetail.ShouldBe("Detail");
        shell.TopBar.UserName.ShouldBe("cashier");
        shell.TopBar.IsSignedIn.ShouldBeTrue();
        shell.TopBar.Languages.Select(l => (l.Code, l.Name.Key, l.IsCurrent)).ShouldBe(
            [("en", "Language.English", true), ("ar", "Language.Arabic", false)]);

        h.Localization.SetLanguage("ar");
        shell.TopBar.Languages.Single(l => l.IsCurrent).Code.ShouldBe("ar");
    }

    [Fact]
    public void TopBar_LicenseChip_AppearsOnlyWhenNotFull_AndUpdatesLive()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();
        shell.TopBar.HasLicenseChip.ShouldBeFalse();

        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Restricted, LicenseReason.Expired));

        shell.TopBar.HasLicenseChip.ShouldBeTrue();
        shell.TopBar.LicenseChipText!.Key.ShouldBe("License.Chip.Restricted");
        shell.TopBar.LicenseChipTone.ShouldBe(BadgeTone.Danger);
        shell.RegisterHeader.LicenseChipText!.Key.ShouldBe("License.Chip.Restricted");
    }

    [Fact]
    public void TopBar_StoreName_FollowsTheDisplaySettings()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();

        h.Display.StoreName = "Al Nour";

        shell.TopBar.StoreName.ShouldBe("Al Nour");
        shell.RegisterHeader.StoreName.ShouldBe("Al Nour");
    }

    [Fact]
    public void RegisterHeader_ClockTicksEveryMinute_OnTheMinuteBoundary()
    {
        using var h = new ShellHarness();
        h.Time.SetUtcNow(new DateTimeOffset(2026, 10, 10, 12, 0, 40, TimeSpan.Zero));
        using var header = new RegisterHeaderViewModel(h.Display, h.License, new ShellHarness.NoShift(), h.Session, new ShellHarness.FakeInputLanguage(), h.Localization, h.Languages, h.DialogHost, h.Ui, h.Time);
        header.Clock.Args!["time"].ShouldBeOfType<DateTimeOffset>().Minute.ShouldBe(0);

        h.Time.Advance(TimeSpan.FromSeconds(19));
        header.Clock.Args!["time"].ShouldBeOfType<DateTimeOffset>().Minute.ShouldBe(0);
        h.Time.Advance(TimeSpan.FromSeconds(1));
        header.Clock.Args!["time"].ShouldBeOfType<DateTimeOffset>().Minute.ShouldBe(1);
        h.Time.Advance(TimeSpan.FromMinutes(1));
        header.Clock.Args!["time"].ShouldBeOfType<DateTimeOffset>().Minute.ShouldBe(2);
        header.Clock.Key.ShouldBe("Shell.Clock.Time");
    }

    [Fact]
    public void RegisterHeader_InputLanguageChip_ShownOnlyWithMultipleInputLanguages()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();

        shell.RegisterHeader.ShowInputLanguage.ShouldBeTrue();
        shell.RegisterHeader.InputLanguageTag.ShouldBe("EN");

        using var single = new RegisterHeaderViewModel(h.Display, h.License, new ShellHarness.NoShift(), h.Session, new NoInputLanguages(), h.Localization, h.Languages, h.DialogHost, h.Ui, h.Time);
        single.ShowInputLanguage.ShouldBeFalse();
    }

    [Fact]
    public void StatusBar_PrinterIndicator_ExistsOnlyForAnEnabledPrinter()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();
        shell.StatusBar.Indicators.ShouldBeEmpty();

        h.Hardware.ReceiptPrinter = HardwareCapability.Ready;
        h.Hardware.RaiseChanged();
        shell.StatusBar.Indicators.Single().Text.Key.ShouldBe("Status.Printer.Ready");
        shell.StatusBar.Indicators.Single().Tone.ShouldBe(BadgeTone.Neutral);

        h.Hardware.ReceiptPrinter = HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding);
        h.Hardware.RaiseChanged();
        shell.StatusBar.Indicators.Single().Text.Key.ShouldBe("Status.Printer.Offline");
        shell.StatusBar.Indicators.Single().Tone.ShouldBe(BadgeTone.Warning);

        h.Hardware.ReceiptPrinter = HardwareCapability.Disabled;
        h.Hardware.RaiseChanged();
        shell.StatusBar.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void StatusBar_DrawerNeverHasAnIdleIndicator()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();

        h.Hardware.CashDrawer = HardwareCapability.Ready;
        h.Hardware.RaiseChanged();

        shell.StatusBar.Indicators.ShouldBeEmpty();
    }

    [Fact]
    public void StatusBar_DatabaseIndicator_AppearsOnlyWhileUnavailable()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();

        h.Database.ReportUnavailable();

        var indicator = shell.StatusBar.Indicators.Single();
        indicator.Id.ShouldBe("database");
        indicator.Tone.ShouldBe(BadgeTone.Danger);
        indicator.Text.Key.ShouldBe("Status.Database.Unavailable");
    }

    [Fact]
    public void StatusBar_DeviceNeedingAttention_SetsAPersistentNotice_ForAManagerWithoutASettingsPage()
    {
        using var h = new ShellHarness();
        h.SignIn(PermissionCodes.SettingsDeviceManage);
        h.Hardware.ReceiptPrinter = HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding);
        using var shell = h.CreateShell();

        var message = shell.StatusBar.Message!;

        message.Text.Key.ShouldBe("Hardware.Notice.ReceiptPrinter.DeviceNotResponding");
        message.Severity.ShouldBe(StatusSeverity.Warning);
        message.Action.ShouldBeNull();
        shell.StatusBar.RunActionCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task StatusBar_ManagerWithAHardwareSettingsPage_GetsTheSettingsAction()
    {
        using var h = new ShellHarness(
            ShellHarness.Dest<AdminPage>(WellKnownDestinations.HardwareSettings, PermissionCodes.SettingsDeviceManage, NavigationGroup.Administration));
        h.SignIn(PermissionCodes.SettingsDeviceManage);
        h.Hardware.ReceiptPrinter = HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding);
        using var shell = h.CreateShell();

        shell.StatusBar.Message!.Action!.Label.Key.ShouldBe("Hardware.Notice.Action.OpenSettings");
        await shell.StatusBar.RunActionCommand.ExecuteAsync(null);

        h.Navigation.CurrentDestination!.Id.ShouldBe(WellKnownDestinations.HardwareSettings);
    }

    [Fact]
    public void StatusBar_AUserWithoutDevicePermission_IsToldToAskAManager_UnlessTheNoticeAlreadySaysSo()
    {
        using var h = new ShellHarness();
        h.SignIn(PermissionCodes.SalesCreate);
        h.Hardware.ReceiptPrinter = HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding);
        using var shell = h.CreateShell();

        shell.StatusBar.Message!.Text.Key.ShouldBe("Hardware.Notice.AskManager");
        shell.StatusBar.Message.Text.Args!["notice"].ShouldBeOfType<YourPOS.Presentation.Localization.LocalizedText>()
            .Key.ShouldBe("Hardware.Notice.ReceiptPrinter.DeviceNotResponding");

        h.Hardware.ReceiptPrinter = HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings);
        h.Hardware.RaiseChanged();
        shell.StatusBar.Message!.Text.Key.ShouldBe("Hardware.Notice.ReceiptPrinter.InvalidSettings");
    }

    [Fact]
    public void StatusBar_TheNotice_ClearsWhenTheDeviceRecovers()
    {
        using var h = new ShellHarness();
        h.SignIn(PermissionCodes.SettingsDeviceManage);
        h.Hardware.CashDrawer = HardwareCapability.ConfigurationError(HardwareIssue.DrawerRequiresPrinter);
        using var shell = h.CreateShell();
        shell.StatusBar.HasMessage.ShouldBeTrue();

        h.Hardware.CashDrawer = HardwareCapability.Disabled;
        h.Hardware.RaiseChanged();

        shell.StatusBar.HasMessage.ShouldBeFalse();
    }

    [Fact]
    public void StatusBar_Message_ReflectsTransientPostings_AssertivenessAndDismissal()
    {
        using var h = new ShellHarness();
        using var shell = h.CreateShell();

        h.Status.Post(new StatusMessage(YourPOS.Presentation.Localization.LocalizedText.Of("Status.Hello"), StatusSeverity.Error, KeyHint: "Ctrl+Z"));

        shell.StatusBar.HasMessage.ShouldBeTrue();
        shell.StatusBar.IsAssertive.ShouldBeTrue();
        shell.StatusBar.HasKeyHint.ShouldBeTrue();
        shell.StatusBar.DismissMessageCommand.Execute(null);
        shell.StatusBar.HasMessage.ShouldBeFalse();
    }

    [Fact]
    public void NoticesThatNameHardwareSettings_MatchTheirEnglishText()
    {
        var table = ResourceFiles.English();
        foreach (var device in Enum.GetValues<HardwareDevice>())
        {
            foreach (var issue in Enum.GetValues<HardwareIssue>())
            {
                if (!table.TryGetValue(HardwareNotices.KeyFor(device, issue), out var text))
                {
                    continue;
                }

                StatusBarViewModel.NoticeNamesHardwareSettings(device, issue)
                    .ShouldBe(text.Contains("Settings → Hardware", StringComparison.Ordinal), $"{device}/{issue}: {text}");
            }
        }
    }

    private sealed class NoInputLanguages : IInputLanguageMonitor
    {
        public string? CurrentLanguageTag => "EN";

        public bool HasMultipleLanguages => false;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }
}
