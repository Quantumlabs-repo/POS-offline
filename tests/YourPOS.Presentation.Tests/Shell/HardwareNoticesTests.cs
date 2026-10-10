using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Tests.Shell;

public sealed class HardwareNoticesTests
{
    [Fact]
    public void For_OnlyDevicesNeedingAttention_ProduceNotices()
    {
        var profile = new StubProfile(
            HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding),
            HardwareCapability.Disabled);

        HardwareNotices.For(profile).Select(text => text.Key)
            .ShouldBe([HardwareNotices.KeyFor(HardwareDevice.ReceiptPrinter, HardwareIssue.DeviceNotResponding)]);
    }

    [Fact]
    public void For_ReadyAndDisabled_ProduceNothing()
        => HardwareNotices.For(new StubProfile(HardwareCapability.Ready, HardwareCapability.Disabled)).ShouldBeEmpty();

    [Fact]
    public void KeyFor_FollowsResourceKeyFormat()
        => HardwareNotices.KeyFor(HardwareDevice.CashDrawer, HardwareIssue.DeviceNotResponding)
            .ShouldBe("Hardware.Notice.CashDrawer.DeviceNotResponding");
}
