using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Shell;

namespace YourPOS.Presentation.Tests.Shell;

public sealed class ShortcutCatalogTests
{
    private static readonly ShortcutEntry[] Entries =
    [
        new("G", "F1", LocalizedText.Of("a")),
        new("R", "F7", LocalizedText.Of("b"), HardwareDevice.ReceiptPrinter),
        new("R", "F11", LocalizedText.Of("c"), HardwareDevice.CashDrawer),
    ];

    [Fact]
    public void DeviceShortcuts_AreListedOnlyWhileTheDeviceIsUsable()
    {
        var hardware = new StubProfile(HardwareCapability.Disabled, HardwareCapability.Disabled);
        var catalog = new ShortcutCatalog(Entries, hardware);
        catalog.Current.Select(e => e.Keys).ShouldBe(["F1"]);

        hardware.ReceiptPrinter = HardwareCapability.Ready;
        catalog.Current.Select(e => e.Keys).ShouldBe(["F1", "F7"]);

        hardware.CashDrawer = HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding);
        catalog.Current.Select(e => e.Keys).ShouldBe(["F1", "F7"]);

        hardware.CashDrawer = HardwareCapability.Ready;
        catalog.Current.Select(e => e.Keys).ShouldBe(["F1", "F7", "F11"]);
    }

    [Fact]
    public void TheSheet_GroupsEntriesInRegistrationOrder()
    {
        var sheet = new ShortcutSheetViewModel(Entries);

        sheet.Groups.Select(g => g.Title.Key).ShouldBe(["G", "R"]);
        sheet.Groups[1].Entries.Select(e => e.Keys).ShouldBe(["F7", "F11"]);
        sheet.Title.Key.ShouldBe("Shortcuts.Sheet.Title");
    }

    [Fact]
    public void GlobalEntries_NeverMentionDeviceKeys()
        => ShortcutCatalog.GlobalEntries.ShouldAllBe(entry => entry.RequiresDevice == null);
}
