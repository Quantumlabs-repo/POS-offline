namespace YourPOS.Application.Abstractions.Hardware;

/// <summary>
/// Pure U10 rules turning the configured switches into effective device states. A drawer that opens through the
/// receipt printer while the printer is disabled is <see cref="CashDrawerState.Misconfigured"/>, never a startup failure.
/// </summary>
public static class HardwareStateEvaluator
{
    public static (ReceiptPrinterState Printer, CashDrawerState Drawer) Evaluate(
        bool receiptPrinterEnabled, bool cashDrawerEnabled, CashDrawerConnection connection)
    {
        var printer = receiptPrinterEnabled ? ReceiptPrinterState.Enabled : ReceiptPrinterState.Disabled;

        var drawer = (cashDrawerEnabled, connection, receiptPrinterEnabled) switch
        {
            (false, _, _) => CashDrawerState.Disabled,
            (true, CashDrawerConnection.ThroughReceiptPrinter, false) => CashDrawerState.Misconfigured,
            _ => CashDrawerState.Enabled,
        };

        return (printer, drawer);
    }

    /// <summary>The save-time rule enforced by UpdateMachineSettingsCommand (<c>Hardware.DrawerRequiresPrinter</c>).</summary>
    public static bool IsValidCombination(bool receiptPrinterEnabled, bool cashDrawerEnabled, CashDrawerConnection connection)
        => !(cashDrawerEnabled && connection == CashDrawerConnection.ThroughReceiptPrinter && !receiptPrinterEnabled);
}
