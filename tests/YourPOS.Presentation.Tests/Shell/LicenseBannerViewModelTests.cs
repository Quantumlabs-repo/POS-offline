using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Authorization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Shell;

public sealed class LicenseBannerViewModelTests
{
    private static readonly DateTimeOffset Expiry = new(2026, 10, 14, 0, 0, 0, TimeSpan.Zero);

    private static ShellHarness HarnessWithLicensePage()
        => new(ShellHarness.Dest<DashboardPage>(WellKnownDestinations.License, PermissionCodes.LicenseManage));

    private static LicenseBannerViewModel Banner(ShellHarness h) => new(h.License, h.Navigation, h.Session, h.Ui, h.Time);

    [Fact]
    public void Full_HasNoBanner_AndNoChip()
    {
        using var h = new ShellHarness();
        using var banner = Banner(h);

        banner.IsVisible.ShouldBeFalse();
        banner.Message.ShouldBeNull();
        LicensePresentation.ChipFor(h.License.Current, h.Time.GetUtcNow()).ShouldBeNull();
    }

    [Fact]
    public void Warning_IsSubtle_DismissibleOncePerLocalDay_AndShowsTheDate()
    {
        using var h = new ShellHarness();
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Warning, expiresAt: Expiry, daysRemaining: 4));
        using var banner = Banner(h);

        banner.IsVisible.ShouldBeTrue();
        banner.Severity.ShouldBe(LicenseBannerSeverity.Warning);
        banner.IsDismissible.ShouldBeTrue();
        banner.Message!.Key.ShouldBe("License.Banner.Warning");
        banner.Message.Args!["date"].ShouldBeOfType<DateTimeOffset>().Date.ShouldBe(Expiry.Date);

        banner.DismissCommand.Execute(null);
        banner.IsVisible.ShouldBeFalse();
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Warning, expiresAt: Expiry, daysRemaining: 4));
        banner.IsVisible.ShouldBeFalse();

        h.Time.Advance(TimeSpan.FromDays(1));
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Warning, expiresAt: Expiry, daysRemaining: 3));
        banner.IsVisible.ShouldBeTrue();
    }

    [Fact]
    public void Grace_IsNotDismissible_AndCountsTheRemainingDaysWithAPluralMessage()
    {
        using var h = new ShellHarness();
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Grace, LicenseReason.Expired, Expiry, graceEndsAt: h.Time.GetUtcNow().AddDays(3).AddHours(-1)));
        using var banner = Banner(h);

        banner.Severity.ShouldBe(LicenseBannerSeverity.Grace);
        banner.IsDismissible.ShouldBeFalse();
        banner.Message!.Key.ShouldBe("License.Banner.Grace");
        banner.Message.PluralCount.ShouldBe(3);
        banner.DismissCommand.Execute(null);
        banner.IsVisible.ShouldBeTrue();
    }

    [Theory]
    [InlineData(LicenseMode.Restricted, LicenseReason.Expired, "License.Banner.Reason.Expired")]
    [InlineData(LicenseMode.Restricted, LicenseReason.ClockRollback, "License.Banner.Reason.ClockRollback")]
    [InlineData(LicenseMode.Invalid, LicenseReason.NoLicense, "License.Banner.Reason.NoLicense")]
    [InlineData(LicenseMode.Invalid, LicenseReason.DeviceMismatch, "License.Banner.Reason.DeviceMismatch")]
    [InlineData(LicenseMode.Invalid, LicenseReason.None, "License.Banner.Reason.Unknown")]
    public void RestrictedAndInvalid_ShowTheReasonSpecificSentence(LicenseMode mode, LicenseReason reason, string key)
    {
        using var h = new ShellHarness();
        h.License.Set(FakeLicenseState.Snapshot(mode, reason));
        using var banner = Banner(h);

        banner.Severity.ShouldBe(LicenseBannerSeverity.Restricted);
        banner.IsDismissible.ShouldBeFalse();
        banner.Message!.Key.ShouldBe(key);
    }

    [Fact]
    public void EveryReasonHasABannerSentence()
    {
        foreach (var reason in Enum.GetValues<LicenseReason>())
        {
            LicenseBannerViewModel.RestrictedMessageKey(reason).ShouldStartWith("License.Banner.Reason.");
        }
    }

    [Fact]
    public void TheAction_AppearsOnlyWhenALicensePageIsRegisteredAndPermitted()
    {
        using var without = new ShellHarness();
        without.License.Set(FakeLicenseState.Snapshot(LicenseMode.Restricted, LicenseReason.Expired));
        using var noPage = Banner(without);
        noPage.HasAction.ShouldBeFalse();

        using var h = HarnessWithLicensePage();
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Restricted, LicenseReason.Expired));
        using var banner = Banner(h);
        banner.HasAction.ShouldBeFalse();

        h.SignIn(PermissionCodes.LicenseManage);
        banner.ActionLabel!.Key.ShouldBe("License.Banner.Action.Renew");

        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Invalid, LicenseReason.NoLicense));
        banner.ActionLabel!.Key.ShouldBe("License.Banner.Action.Open");
    }

    [Fact]
    public async Task TheAction_OpensTheLicensePage()
    {
        using var h = HarnessWithLicensePage();
        h.SignIn(PermissionCodes.LicenseManage);
        h.License.Set(FakeLicenseState.Snapshot(LicenseMode.Restricted, LicenseReason.Expired));
        using var banner = Banner(h);

        await banner.OpenLicenseCommand.ExecuteAsync(null);

        h.Navigation.CurrentDestination!.Id.ShouldBe(WellKnownDestinations.License);
    }

    [Theory]
    [InlineData(LicenseMode.Warning, "License.Chip.Warning", BadgeTone.Warning)]
    [InlineData(LicenseMode.Grace, "License.Chip.Grace", BadgeTone.Warning)]
    [InlineData(LicenseMode.Restricted, "License.Chip.Restricted", BadgeTone.Danger)]
    [InlineData(LicenseMode.Invalid, "License.Chip.Invalid", BadgeTone.Danger)]
    public void Chips_FollowTheModeTable(LicenseMode mode, string key, BadgeTone tone)
    {
        var snapshot = FakeLicenseState.Snapshot(mode, expiresAt: Expiry, graceEndsAt: Expiry.AddDays(7), daysRemaining: 4);

        var chip = LicensePresentation.ChipFor(snapshot, Expiry.AddDays(-4))!;

        chip.Text.Key.ShouldBe(key);
        chip.Tone.ShouldBe(tone);
    }

    [Fact]
    public void ChipCounts_AreWholeDaysRoundedUp_AndNeverNegative()
    {
        var now = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

        LicensePresentation.DaysLeftInGrace(FakeLicenseState.Snapshot(LicenseMode.Grace, graceEndsAt: now.AddHours(30)), now).ShouldBe(2);
        LicensePresentation.DaysLeftInGrace(FakeLicenseState.Snapshot(LicenseMode.Grace, graceEndsAt: now.AddDays(-1)), now).ShouldBe(0);
        LicensePresentation.DaysUntilExpiry(FakeLicenseState.Snapshot(LicenseMode.Warning, daysRemaining: -2), now).ShouldBe(0);
        LicensePresentation.DaysUntilExpiry(FakeLicenseState.Snapshot(LicenseMode.Warning, expiresAt: now.AddHours(1)), now).ShouldBe(1);
    }
}
