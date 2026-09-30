using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Hardware;

/// <summary>
/// Reads the <c>Hardware</c> section one device at a time (U15), so a bad printer setting cannot affect the drawer and
/// vice versa. Never throws: binder type errors and range errors become <see cref="DeviceSettingsStatus.Invalid"/> with
/// <c>[Section:Key] reason</c> failures (values are never echoed). A device whose <c>Enabled</c> flag is explicitly
/// <c>false</c> is <see cref="DeviceSettingsStatus.Disabled"/> whatever its other settings contain.
/// </summary>
internal static class HardwareSettingsReader
{
    public static HardwareSettingsRead Read(IConfiguration hardwareSection, bool fileUnreadable)
    {
        ArgumentNullException.ThrowIfNull(hardwareSection);
        if (fileUnreadable)
        {
            return new HardwareSettingsRead(
                DeviceSettingsStatus.Unreadable, DeviceSettingsStatus.Unreadable, new HardwareOptions(), []);
        }

        var failures = new List<string>();
        var printer = new ReceiptPrinterOptions();
        var drawer = new CashDrawerOptions();

        var printerStatus = ReadDevice(
            hardwareSection.GetSection(nameof(HardwareOptions.ReceiptPrinter)), HardwareOptionsValidator.PrinterSection,
            printer, static p => p.Enabled, HardwareOptionsValidator.ValidateReceiptPrinter, failures);
        var drawerStatus = ReadDevice(
            hardwareSection.GetSection(nameof(HardwareOptions.CashDrawer)), HardwareOptionsValidator.DrawerSection,
            drawer, static d => d.Enabled, HardwareOptionsValidator.ValidateCashDrawer, failures);

        return new HardwareSettingsRead(
            printerStatus, drawerStatus, new HardwareOptions { ReceiptPrinter = printer, CashDrawer = drawer }, failures);
    }

    private static DeviceSettingsStatus ReadDevice<TOptions>(
        IConfigurationSection section,
        string sectionPath,
        TOptions options,
        Func<TOptions, bool> isEnabled,
        Func<TOptions, List<string>> validate,
        List<string> failures)
        where TOptions : class
    {
        const string enabledKey = nameof(ReceiptPrinterOptions.Enabled);
        var enabled = section.GetSection(enabledKey);
        if (enabled.Value is { } flag && bool.TryParse(flag, out var on) && !on)
        {
            // A device explicitly switched off needs no valid settings, whatever else the section contains.
            return DeviceSettingsStatus.Disabled;
        }

        // A whole device given as a single value ("ReceiptPrinter": "x") cannot be read at all: report it.
        if (section.Value is not null)
        {
            failures.Add(OptionsFailure.For(sectionPath, "must be an object."));
            return DeviceSettingsStatus.Invalid;
        }

        // No enable flag: the device keeps its default (off), so nothing else is read or reported.
        if (!section.GetChildren().Any(c => string.Equals(c.Key, enabledKey, StringComparison.OrdinalIgnoreCase)))
        {
            return DeviceSettingsStatus.Disabled;
        }

        // Shape errors the binder silently ignores on an enabled (or unknown) device: an enable flag that is not
        // true/false (null, {}, []), or an object/array where a single value is expected.
        var shapeFailures = new List<string>();
        foreach (var child in section.GetChildren())
        {
            if (child.GetChildren().Any())
            {
                shapeFailures.Add(OptionsFailure.For($"{sectionPath}:{child.Key}", "must be a single value."));
            }
            else if (string.Equals(child.Key, enabledKey, StringComparison.OrdinalIgnoreCase) && !bool.TryParse(child.Value, out _))
            {
                shapeFailures.Add(OptionsFailure.For($"{sectionPath}:{enabledKey}", "must be true or false."));
            }
        }

        if (shapeFailures.Count > 0)
        {
            failures.AddRange(shapeFailures);
            return DeviceSettingsStatus.Invalid;
        }

        try
        {
            OptionsSectionBinder.Bind(section, options, sectionPath);
        }
        catch (OptionsValidationException ex)
        {
            failures.AddRange(ex.Failures);
            return DeviceSettingsStatus.Invalid;
        }

        if (!isEnabled(options))
        {
            return DeviceSettingsStatus.Disabled;
        }

        var deviceFailures = validate(options);
        failures.AddRange(deviceFailures);
        return deviceFailures.Count == 0 ? DeviceSettingsStatus.Valid : DeviceSettingsStatus.Invalid;
    }
}

/// <summary>The per-device result of one read. <see cref="Options"/> holds the bound values (defaults where unbound).</summary>
internal sealed record HardwareSettingsRead(
    DeviceSettingsStatus ReceiptPrinter,
    DeviceSettingsStatus CashDrawer,
    HardwareOptions Options,
    IReadOnlyList<string> Failures);
