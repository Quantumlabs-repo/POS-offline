using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// The warning shown for an optional device that is enabled but not usable (U15). Key format:
/// <c>Hardware.Notice.{Device}.{Issue}</c>; the resource coverage test checks every combination the evaluator can produce.
/// Disabled and Ready devices show nothing.
/// </summary>
public static class HardwareNotices
{
    public static IReadOnlyList<LocalizedText> For(IHardwareProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var notices = new List<LocalizedText>(2);
        Add(notices, HardwareDevice.ReceiptPrinter, profile.ReceiptPrinter);
        Add(notices, HardwareDevice.CashDrawer, profile.CashDrawer);
        return notices;
    }

    public static string KeyFor(HardwareDevice device, HardwareIssue issue) => $"Hardware.Notice.{device}.{issue}";

    private static void Add(List<LocalizedText> notices, HardwareDevice device, HardwareCapability capability)
    {
        if (capability.NeedsAttention)
        {
            notices.Add(LocalizedText.Of(KeyFor(device, capability.Issue)));
        }
    }
}
