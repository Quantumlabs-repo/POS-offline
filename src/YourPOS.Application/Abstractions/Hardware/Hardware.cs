namespace YourPOS.Application.Abstractions.Hardware;

/// <summary>How the cash drawer is triggered (U10).</summary>
public enum CashDrawerConnection
{
    ThroughReceiptPrinter,
    Direct,
}

/// <summary>The optional peripherals (U10). Optional hardware is never a startup dependency (U15).</summary>
public enum HardwareDevice
{
    ReceiptPrinter,
    CashDrawer,
}

/// <summary>
/// Effective state of one optional hardware capability (U15). Only <see cref="Ready"/> allows device actions;
/// <see cref="ConfigurationError"/> and <see cref="Unavailable"/> disable only that capability and show a warning.
/// </summary>
public enum HardwareCapabilityState
{
    /// <summary>Turned off in Settings → Hardware. No initialization, no warning, no attempt.</summary>
    Disabled,

    /// <summary>Enabled and correctly configured; nothing has reported it failing.</summary>
    Ready,

    /// <summary>Enabled, but its settings are invalid, contradictory or unreadable. Fixed in Settings → Hardware.</summary>
    ConfigurationError,

    /// <summary>Correctly configured, but the device (or the device it depends on) is not available.</summary>
    Unavailable,
}

/// <summary>Why a capability is not <see cref="HardwareCapabilityState.Ready"/>; selects the warning text.</summary>
public enum HardwareIssue
{
    None,

    /// <summary>A setting of this device is missing, out of range or of the wrong type.</summary>
    InvalidSettings,

    /// <summary>The machine settings file could not be parsed, so the device's settings are unknown.</summary>
    SettingsFileUnreadable,

    /// <summary>The drawer is enabled through the receipt printer while the printer is disabled (U10 rule 3).</summary>
    DrawerRequiresPrinter,

    /// <summary>The drawer opens through the receipt printer, and the printer is not Ready.</summary>
    ReceiptPrinterNotReady,

    /// <summary>The device adapter reported the device missing, disconnected or not responding (Phase 13).</summary>
    DeviceNotResponding,
}

/// <summary>A device's effective state plus the reason when it is not Ready.</summary>
public sealed record HardwareCapability(HardwareCapabilityState State, HardwareIssue Issue)
{
    public static HardwareCapability Disabled { get; } = new(HardwareCapabilityState.Disabled, HardwareIssue.None);

    public static HardwareCapability Ready { get; } = new(HardwareCapabilityState.Ready, HardwareIssue.None);

    public static HardwareCapability ConfigurationError(HardwareIssue issue) => new(HardwareCapabilityState.ConfigurationError, issue);

    public static HardwareCapability Unavailable(HardwareIssue issue) => new(HardwareCapabilityState.Unavailable, issue);

    /// <summary>Device actions (print, open drawer, F11, automatic open, test) are possible only when Ready.</summary>
    public bool IsReady => State == HardwareCapabilityState.Ready;

    /// <summary>The device is enabled but not usable: the UI shows a warning and offers the fix in Settings → Hardware.</summary>
    public bool NeedsAttention => State is HardwareCapabilityState.ConfigurationError or HardwareCapabilityState.Unavailable;
}

/// <summary>
/// Effective state of the optional devices (U10 rule 4, U15). Re-read when machine settings change and when a device
/// adapter reports availability; never throws and never fails startup, whatever the machine file contains.
/// </summary>
public interface IHardwareProfile
{
    HardwareCapability ReceiptPrinter { get; }

    HardwareCapability CashDrawer { get; }

    CashDrawerConnection CashDrawerConnection { get; }

    /// <summary>Raised (possibly off the UI thread) once per distinct change of either capability.</summary>
    event EventHandler? Changed;
}
