namespace YourPOS.Application.Abstractions.Hardware;

/// <summary>How the cash drawer is triggered (U10).</summary>
public enum CashDrawerConnection
{
    ThroughReceiptPrinter,
    Direct,
}

public enum ReceiptPrinterState
{
    Disabled,
    Enabled,
}

/// <summary><see cref="Misconfigured"/>: enabled through the receipt printer while the printer is disabled (U10 rule 3).</summary>
public enum CashDrawerState
{
    Disabled,
    Enabled,
    Misconfigured,
}

/// <summary>
/// Effective state of the optional devices (U10 rule 4). Re-read when machine settings change; never fails startup.
/// </summary>
public interface IHardwareProfile
{
    ReceiptPrinterState ReceiptPrinter { get; }

    CashDrawerState CashDrawer { get; }

    CashDrawerConnection CashDrawerConnection { get; }

    event EventHandler? Changed;
}
