using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Hardware;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// The machine-local <c>Hardware</c> section (U10, ARCHITECTURE §12). Both devices are optional and disabled by default.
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
/// Structural (range) validation only. The drawer-requires-printer rule is deliberately NOT checked here: a hand-edited
/// file in that state must start normally with the drawer <see cref="CashDrawerState.Misconfigured"/> (U10 rule 3).
/// </summary>
internal sealed class HardwareOptionsValidator : IValidateOptions<HardwareOptions>
{
    /// <summary>ESC/POS <c>ESC p m t1 t2</c> encodes pulse times as 0–255 units of 2 ms.</summary>
    internal const int MaxPulseMs = 510;

    internal const int MaxNameLength = 256;

    public ValidateOptionsResult Validate(string? name, HardwareOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        const string p = HardwareOptions.SectionName + ":ReceiptPrinter";
        const string d = HardwareOptions.SectionName + ":CashDrawer";

        if (options.ReceiptPrinter is null)
        {
            failures.Add(OptionsFailure.For(p, "is required."));
        }
        else
        {
            if (options.ReceiptPrinter.PaperWidthMm is not (80 or 58))
            {
                failures.Add(OptionsFailure.For($"{p}:PaperWidthMm", "must be 80 or 58."));
            }

            if (options.ReceiptPrinter.PrinterName?.Length > MaxNameLength)
            {
                failures.Add(OptionsFailure.For($"{p}:PrinterName", $"must be at most {MaxNameLength} characters."));
            }
        }

        if (options.CashDrawer is null)
        {
            failures.Add(OptionsFailure.For(d, "is required."));
        }
        else
        {
            if (!Enum.IsDefined(options.CashDrawer.Connection))
            {
                failures.Add(OptionsFailure.For($"{d}:Connection", "must be ThroughReceiptPrinter or Direct."));
            }

            if (options.CashDrawer.Pin is not (2 or 5))
            {
                failures.Add(OptionsFailure.For($"{d}:Pin", "must be 2 or 5."));
            }

            if (options.CashDrawer.PulseOnMs is < 2 or > MaxPulseMs)
            {
                failures.Add(OptionsFailure.For($"{d}:PulseOnMs", $"must be between 2 and {MaxPulseMs}."));
            }

            if (options.CashDrawer.PulseOffMs is < 2 or > MaxPulseMs)
            {
                failures.Add(OptionsFailure.For($"{d}:PulseOffMs", $"must be between 2 and {MaxPulseMs}."));
            }

            if (options.CashDrawer.DirectPortName?.Length > MaxNameLength)
            {
                failures.Add(OptionsFailure.For($"{d}:DirectPortName", $"must be at most {MaxNameLength} characters."));
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
