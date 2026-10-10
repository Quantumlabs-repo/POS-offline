using YourPOS.Application.Abstractions.Hardware;

namespace YourPOS.Presentation.Tests.Shell;

internal sealed class StubProfile(HardwareCapability printer, HardwareCapability drawer) : IHardwareProfile
{
    public event EventHandler? Changed;

    public HardwareCapability ReceiptPrinter { get; set; } = printer;

    public HardwareCapability CashDrawer { get; set; } = drawer;

    public CashDrawerConnection CashDrawerConnection => CashDrawerConnection.ThroughReceiptPrinter;

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
