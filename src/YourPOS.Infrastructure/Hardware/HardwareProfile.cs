using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Hardware;

/// <summary>
/// Effective device states from the machine-local <see cref="HardwareOptions"/> (U10 rule 4, ARCHITECTURE §15).
/// Re-read without restart when <c>appsettings.machine.json</c> reloads; raises <see cref="Changed"/> once per distinct
/// change and logs a Warning once per change that leaves the drawer <see cref="CashDrawerState.Misconfigured"/>.
/// Never throws for a bad machine file (U10: hardware never stops the POS): an edit that fails binding or range
/// validation keeps the last good state and logs a Warning naming the setting; if no good state exists yet (first
/// resolved after the bad edit) both devices are treated as disabled. It builds options through
/// <see cref="IOptionsFactory{TOptions}"/> on each configuration change, so it never depends on the options monitor
/// cache (which stays empty, and throws on read, after an invalid reload).
/// </summary>
public sealed partial class HardwareProfile : IHardwareProfile, IDisposable
{
    private readonly IOptionsFactory<HardwareOptions> _factory;
    private readonly ILogger<HardwareProfile> _logger;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly Lock _gate = new();
    private Snapshot _current;

    public HardwareProfile(
        IOptionsFactory<HardwareOptions> factory,
        IEnumerable<IOptionsChangeTokenSource<HardwareOptions>> changeSources,
        ILogger<HardwareProfile> logger)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(changeSources);
        ArgumentNullException.ThrowIfNull(logger);
        _factory = factory;
        _logger = logger;
        _current = TryRead(out var options) ? Snapshot.From(options) : Snapshot.From(new HardwareOptions());
        WarnIfMisconfigured(_current);

        foreach (var source in changeSources)
        {
            if (string.Equals(source.Name ?? Options.DefaultName, Options.DefaultName, StringComparison.Ordinal))
            {
                _subscriptions.Add(ChangeToken.OnChange(source.GetChangeToken, OnConfigurationChanged));
            }
        }
    }

    public event EventHandler? Changed;

    public ReceiptPrinterState ReceiptPrinter => Volatile.Read(ref _current).Printer;

    public CashDrawerState CashDrawer => Volatile.Read(ref _current).Drawer;

    public CashDrawerConnection CashDrawerConnection => Volatile.Read(ref _current).Connection;

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }

    private void OnConfigurationChanged()
    {
        if (!TryRead(out var options))
        {
            return;
        }

        var next = Snapshot.From(options);
        lock (_gate)
        {
            // A file save can raise several reload notifications; only a distinct configuration counts as a change.
            if (next == _current)
            {
                return;
            }

            Volatile.Write(ref _current, next);
        }

        LogChanged(_logger, next.Printer, next.Drawer, next.Connection);
        WarnIfMisconfigured(next);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool TryRead(out HardwareOptions options)
    {
        try
        {
            options = _factory.Create(Options.DefaultName);
            return true;
        }
        catch (OptionsValidationException ex)
        {
            LogInvalidSettings(_logger, string.Join(" ", ex.Failures));
        }
        catch (InvalidOperationException ex)
        {
            // Defensive: a binder failure not already converted by OptionsSectionBinder.
            LogInvalidSettings(_logger, ex.GetType().Name);
        }

        options = null!;
        return false;
    }

    private void WarnIfMisconfigured(Snapshot snapshot)
    {
        if (snapshot.Drawer == CashDrawerState.Misconfigured)
        {
            LogMisconfigured(_logger);
        }
    }

    [LoggerMessage(EventId = 1503, Level = LogLevel.Warning,
        Message = "Hardware settings in the machine file are invalid and were not applied; the previous device states stay in force: {Failures}")]
    private static partial void LogInvalidSettings(ILogger logger, string failures);

    [LoggerMessage(EventId = 1501, Level = LogLevel.Information,
        Message = "Hardware settings changed: receipt printer {PrinterState}, cash drawer {DrawerState} ({DrawerConnection})")]
    private static partial void LogChanged(ILogger logger, ReceiptPrinterState printerState, CashDrawerState drawerState, CashDrawerConnection drawerConnection);

    [LoggerMessage(EventId = 1502, Level = LogLevel.Warning,
        Message = "Cash drawer is Misconfigured: it is enabled through the receipt printer while the receipt printer is disabled. Drawer actions are disabled until the printer is enabled or the connection is set to Direct.")]
    private static partial void LogMisconfigured(ILogger logger);

    private sealed record Snapshot(
        ReceiptPrinterState Printer,
        CashDrawerState Drawer,
        CashDrawerConnection Connection,
        string? PrinterName,
        int PaperWidthMm,
        int Pin,
        int PulseOnMs,
        int PulseOffMs,
        string? DirectPortName)
    {
        public static Snapshot From(HardwareOptions options)
        {
            var printer = options.ReceiptPrinter ?? new ReceiptPrinterOptions();
            var drawer = options.CashDrawer ?? new CashDrawerOptions();
            var (printerState, drawerState) = HardwareStateEvaluator.Evaluate(printer.Enabled, drawer.Enabled, drawer.Connection);
            return new Snapshot(printerState, drawerState, drawer.Connection, printer.PrinterName, printer.PaperWidthMm,
                drawer.Pin, drawer.PulseOnMs, drawer.PulseOffMs, drawer.DirectPortName);
        }
    }
}
