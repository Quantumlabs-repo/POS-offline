using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Hardware;

/// <summary>
/// Effective hardware capabilities (U10 rule 4, U15; ARCHITECTURE §12, §15) from the machine-local <c>Hardware</c>
/// section plus the availability reported by device adapters. Optional hardware is never a startup dependency: this
/// class never throws for any machine-file content, needs no device to be present, and is not an options validator.
/// A bad setting puts only that device into <see cref="HardwareCapabilityState.ConfigurationError"/> (Warning logged
/// once per distinct change, naming the keys but never the values); the rest of the POS is unaffected. Re-read without
/// restart when <c>appsettings.machine.json</c> reloads; <see cref="Changed"/> is raised once per distinct change.
/// </summary>
public sealed partial class HardwareProfile : IHardwareProfile, IDisposable
{
    private readonly IConfiguration _section;
    private readonly MachineSettingsFileStatus _fileStatus;
    private readonly ILogger<HardwareProfile> _logger;
    private readonly IDisposable _subscription;
    private readonly Lock _gate = new();
    private bool _printerResponding = true;
    private bool _drawerResponding = true;
    private Snapshot _current;

    public HardwareProfile(IConfiguration hardwareSection, MachineSettingsFileStatus fileStatus, ILogger<HardwareProfile> logger)
    {
        ArgumentNullException.ThrowIfNull(hardwareSection);
        ArgumentNullException.ThrowIfNull(fileStatus);
        ArgumentNullException.ThrowIfNull(logger);
        _section = hardwareSection;
        _fileStatus = fileStatus;
        _logger = logger;

        _current = Compute();
        LogAttention(_current);
        _subscription = ChangeToken.OnChange(hardwareSection.GetReloadToken, Refresh);

        // A reload between the first read and the subscription would otherwise be missed.
        Refresh();
    }

    public event EventHandler? Changed;

    public HardwareCapability ReceiptPrinter => Volatile.Read(ref _current).Printer;

    public HardwareCapability CashDrawer => Volatile.Read(ref _current).Drawer;

    public CashDrawerConnection CashDrawerConnection
        => Volatile.Read(ref _current).Options.CashDrawer.Connection is var connection && Enum.IsDefined(connection)
            ? connection
            : CashDrawerConnection.ThroughReceiptPrinter;

    /// <summary>The bound settings for Infrastructure device adapters (Phase 13). Treat as read-only.</summary>
    public HardwareOptions CurrentSettings => Volatile.Read(ref _current).Options;

    /// <summary>
    /// Called by device adapters (Phase 13) when a device stops or starts responding. A configured but unresponsive
    /// device becomes <see cref="HardwareCapabilityState.Unavailable"/>; a drawer wired through the printer follows it.
    /// </summary>
    public void ReportResponding(HardwareDevice device, bool responding)
    {
        lock (_gate)
        {
            if (device == HardwareDevice.ReceiptPrinter)
            {
                _printerResponding = responding;
            }
            else
            {
                _drawerResponding = responding;
            }
        }

        Refresh();
    }

    public void Dispose() => _subscription.Dispose();

    private void Refresh()
    {
        Snapshot next;
        lock (_gate)
        {
            next = Compute();

            // A file save can raise several reload notifications; only a distinct result counts as a change.
            if (next.Equals(_current))
            {
                return;
            }

            Volatile.Write(ref _current, next);
        }

        LogChanged(_logger, next.Printer.State, next.Drawer.State, next.Options.CashDrawer.Connection);
        LogAttention(next);
        RaiseChanged();
    }

    /// <summary>
    /// Runs on the configuration reload thread: one failing subscriber must neither escape into the configuration
    /// system nor keep the others from being notified.
    /// </summary>
    private void RaiseChanged()
    {
        if (Changed is not { } handlers)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler>())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
#pragma warning disable CA1031 // A subscriber's failure is logged; the hardware state itself is already updated.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSubscriberFailed(_logger, ex);
            }
        }
    }

    private Snapshot Compute()
    {
        var read = HardwareSettingsReader.Read(_section, _fileStatus.IsUnreadable);
        var (printer, drawer) = HardwareStateEvaluator.Evaluate(new HardwareStateInput(
            read.ReceiptPrinter, read.CashDrawer, read.Options.CashDrawer.Connection, _printerResponding, _drawerResponding));
        return new Snapshot(printer, drawer, read.Options, string.Join(" ", read.Failures));
    }

    private void LogAttention(Snapshot snapshot)
    {
        if (snapshot.Printer.NeedsAttention)
        {
            LogDeviceNotReady(_logger, HardwareDevice.ReceiptPrinter, snapshot.Printer.State, snapshot.Printer.Issue, snapshot.Failures);
        }

        if (snapshot.Drawer.NeedsAttention)
        {
            LogDeviceNotReady(_logger, HardwareDevice.CashDrawer, snapshot.Drawer.State, snapshot.Drawer.Issue, snapshot.Failures);
        }
    }

    [LoggerMessage(EventId = 1501, Level = LogLevel.Information,
        Message = "Hardware state changed: receipt printer {PrinterState}, cash drawer {DrawerState} ({DrawerConnection})")]
    private static partial void LogChanged(ILogger logger, HardwareCapabilityState printerState, HardwareCapabilityState drawerState, CashDrawerConnection drawerConnection);

    [LoggerMessage(EventId = 1502, Level = LogLevel.Warning,
        Message = "{Device} is {State} ({Issue}); its functions are unavailable until corrected in Settings → Hardware. The rest of the POS is unaffected. {Failures}")]
    private static partial void LogDeviceNotReady(ILogger logger, HardwareDevice device, HardwareCapabilityState state, HardwareIssue issue, string failures);

    [LoggerMessage(EventId = 1503, Level = LogLevel.Error, Message = "A hardware state change subscriber failed")]
    private static partial void LogSubscriberFailed(ILogger logger, Exception exception);

    /// <summary>Value-equal state: capabilities, every bound setting, and the failure keys.</summary>
    private sealed record Snapshot(HardwareCapability Printer, HardwareCapability Drawer, HardwareOptions Options, string Failures)
    {
        public bool Equals(Snapshot? other)
            => other is not null
               && Printer == other.Printer
               && Drawer == other.Drawer
               && string.Equals(Failures, other.Failures, StringComparison.Ordinal)
               && SameSettings(Options, other.Options);

        public override int GetHashCode() => HashCode.Combine(Printer, Drawer, Failures);

        private static bool SameSettings(HardwareOptions a, HardwareOptions b)
            => (a.ReceiptPrinter.Enabled, a.ReceiptPrinter.PrinterName, a.ReceiptPrinter.PaperWidthMm,
                    a.CashDrawer.Enabled, a.CashDrawer.Connection, a.CashDrawer.Pin, a.CashDrawer.PulseOnMs, a.CashDrawer.PulseOffMs, a.CashDrawer.DirectPortName)
               == (b.ReceiptPrinter.Enabled, b.ReceiptPrinter.PrinterName, b.ReceiptPrinter.PaperWidthMm,
                    b.CashDrawer.Enabled, b.CashDrawer.Connection, b.CashDrawer.Pin, b.CashDrawer.PulseOnMs, b.CashDrawer.PulseOffMs, b.CashDrawer.DirectPortName);
    }
}
