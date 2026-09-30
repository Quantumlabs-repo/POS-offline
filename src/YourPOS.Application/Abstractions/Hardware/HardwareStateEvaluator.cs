namespace YourPOS.Application.Abstractions.Hardware;

/// <summary>What the machine settings say about one device, after per-device validation (U15).</summary>
public enum DeviceSettingsStatus
{
    /// <summary><c>Enabled = false</c>. Other settings of the device are ignored, even if invalid.</summary>
    Disabled,

    /// <summary>Enabled, and every setting the device needs is present and valid.</summary>
    Valid,

    /// <summary>Enabled (or the enable flag itself is unreadable) with a missing, out-of-range or wrong-type setting.</summary>
    Invalid,

    /// <summary>The machine settings file could not be parsed at all.</summary>
    Unreadable,
}

/// <summary>Inputs of <see cref="HardwareStateEvaluator.Evaluate"/>. Availability defaults to "responding".</summary>
public sealed record HardwareStateInput(
    DeviceSettingsStatus ReceiptPrinter,
    DeviceSettingsStatus CashDrawer,
    CashDrawerConnection Connection,
    bool ReceiptPrinterResponding = true,
    bool CashDrawerResponding = true);

/// <summary>
/// Pure U10/U15 rules turning per-device settings and availability into effective capabilities. Every input maps to a
/// state; none is a startup failure. A device's problem disables only that device, except that a drawer opening
/// through the receipt printer depends on the printer being Ready. A direct drawer is independent of the printer.
/// </summary>
public static class HardwareStateEvaluator
{
    public static (HardwareCapability Printer, HardwareCapability Drawer) Evaluate(HardwareStateInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var printer = EvaluateDevice(input.ReceiptPrinter, input.ReceiptPrinterResponding);
        return (printer, EvaluateDrawer(input, printer));
    }

    /// <summary>The save-time rule enforced by UpdateMachineSettingsCommand (<c>Hardware.DrawerRequiresPrinter</c>).</summary>
    public static bool IsValidCombination(bool receiptPrinterEnabled, bool cashDrawerEnabled, CashDrawerConnection connection)
        => !(cashDrawerEnabled && connection == CashDrawerConnection.ThroughReceiptPrinter && !receiptPrinterEnabled);

    private static HardwareCapability EvaluateDrawer(HardwareStateInput input, HardwareCapability printer)
    {
        if (input.CashDrawer != DeviceSettingsStatus.Valid || input.Connection == CashDrawerConnection.Direct)
        {
            return EvaluateDevice(input.CashDrawer, input.CashDrawerResponding);
        }

        // Through the receipt printer: the drawer is only as available as the printer it is wired to.
        return printer.State switch
        {
            HardwareCapabilityState.Disabled => HardwareCapability.ConfigurationError(HardwareIssue.DrawerRequiresPrinter),
            HardwareCapabilityState.Ready => EvaluateDevice(DeviceSettingsStatus.Valid, input.CashDrawerResponding),
            _ => HardwareCapability.Unavailable(HardwareIssue.ReceiptPrinterNotReady),
        };
    }

    private static HardwareCapability EvaluateDevice(DeviceSettingsStatus settings, bool responding) => settings switch
    {
        DeviceSettingsStatus.Disabled => HardwareCapability.Disabled,
        DeviceSettingsStatus.Invalid => HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings),
        DeviceSettingsStatus.Unreadable => HardwareCapability.ConfigurationError(HardwareIssue.SettingsFileUnreadable),
        _ when !responding => HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding),
        _ => HardwareCapability.Ready,
    };
}
