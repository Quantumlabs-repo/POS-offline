using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Hardware;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// The machine-local <c>Hardware</c> section (U10, ARCHITECTURE §12). Both devices are optional and disabled by default.
/// Optional capability configuration (U15): it is NOT registered with the options system and never validated on
/// start; <c>HardwareSettingsReader</c> binds and validates each device separately and <c>HardwareProfile</c> turns
/// problems into per-device states.
/// </summary>
public sealed class HardwareOptions
{
    public const string SectionName = "Hardware";

    public ReceiptPrinterOptions ReceiptPrinter { get; set; } = new();

    public CashDrawerOptions CashDrawer { get; set; } = new();
}

public sealed class ReceiptPrinterOptions
{
    public bool Enabled { get; set; }

    /// <summary>Windows printer name. Null is valid while the printer is disabled.</summary>
    public string? PrinterName { get; set; }

    /// <summary>80 or 58.</summary>
    public int PaperWidthMm { get; set; } = 80;
}

public sealed class CashDrawerOptions
{
    public bool Enabled { get; set; }

    public CashDrawerConnection Connection { get; set; } = CashDrawerConnection.ThroughReceiptPrinter;

    /// <summary>ESC/POS drawer kick connector pin: 2 or 5.</summary>
    public int Pin { get; set; } = 2;

    public int PulseOnMs { get; set; } = 100;

    public int PulseOffMs { get; set; } = 100;

    /// <summary>Port of a direct drawer-trigger device (for example COM3). Null is valid while unused.</summary>
    public string? DirectPortName { get; set; }
}

/// <summary>
/// Per-device validation of an ENABLED device (U15). It is never registered as an <see cref="IValidateOptions{TOptions}"/>
/// and never runs at startup: a failure only puts that one device into <c>ConfigurationError</c>. A disabled device is
/// not validated at all. The drawer-requires-printer rule is cross-device and lives in <c>HardwareStateEvaluator</c>.
/// Messages have the form <c>[Section:Key] reason</c> and never echo values.
/// </summary>
internal static class HardwareOptionsValidator
{
    /// <summary>ESC/POS <c>ESC p m t1 t2</c> encodes pulse times as 0–255 units of 2 ms.</summary>
    internal const int MaxPulseMs = 510;

    internal const int MaxNameLength = 256;

    internal const string PrinterSection = HardwareOptions.SectionName + ":ReceiptPrinter";

    internal const string DrawerSection = HardwareOptions.SectionName + ":CashDrawer";

    public static List<string> ValidateReceiptPrinter(ReceiptPrinterOptions printer)
    {
        ArgumentNullException.ThrowIfNull(printer);
        var failures = new List<string>();
        const string p = PrinterSection;

        if (printer.PaperWidthMm is not (80 or 58))
        {
            failures.Add(OptionsFailure.For($"{p}:PaperWidthMm", "must be 80 or 58."));
        }

        ValidateName(failures, printer.PrinterName, $"{p}:PrinterName", "is required while the receipt printer is enabled.");
        return failures;
    }

    public static List<string> ValidateCashDrawer(CashDrawerOptions drawer)
    {
        ArgumentNullException.ThrowIfNull(drawer);
        var failures = new List<string>();
        const string d = DrawerSection;

        if (!Enum.IsDefined(drawer.Connection))
        {
            failures.Add(OptionsFailure.For($"{d}:Connection", "must be ThroughReceiptPrinter or Direct."));
        }

        if (drawer.Pin is not (2 or 5))
        {
            failures.Add(OptionsFailure.For($"{d}:Pin", "must be 2 or 5."));
        }

        if (drawer.PulseOnMs is < 2 or > MaxPulseMs)
        {
            failures.Add(OptionsFailure.For($"{d}:PulseOnMs", $"must be between 2 and {MaxPulseMs}."));
        }

        if (drawer.PulseOffMs is < 2 or > MaxPulseMs)
        {
            failures.Add(OptionsFailure.For($"{d}:PulseOffMs", $"must be between 2 and {MaxPulseMs}."));
        }

        if (drawer.Connection == CashDrawerConnection.Direct)
        {
            ValidateName(failures, drawer.DirectPortName, $"{d}:DirectPortName", "is required for a Direct cash drawer.");
        }
        else if (drawer.DirectPortName?.Length > MaxNameLength)
        {
            failures.Add(OptionsFailure.For($"{d}:DirectPortName", $"must be at most {MaxNameLength} characters."));
        }

        return failures;
    }

    private static void ValidateName(List<string> failures, string? value, string key, string requiredMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add(OptionsFailure.For(key, requiredMessage));
        }
        else if (value.Length > MaxNameLength)
        {
            failures.Add(OptionsFailure.For(key, $"must be at most {MaxNameLength} characters."));
        }
    }
}
