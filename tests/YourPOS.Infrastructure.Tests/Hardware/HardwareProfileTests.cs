using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Hardware;

public sealed class HardwareProfileTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData(false, false, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Disabled, CashDrawerState.Disabled)]
    [InlineData(true, false, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Enabled, CashDrawerState.Disabled)]
    [InlineData(false, true, CashDrawerConnection.Direct, ReceiptPrinterState.Disabled, CashDrawerState.Enabled)]
    [InlineData(true, true, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Enabled, CashDrawerState.Enabled)]
    [InlineData(false, true, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Disabled, CashDrawerState.Misconfigured)]
    public void Effective_states_follow_U10(bool printer, bool drawer, CashDrawerConnection connection, ReceiptPrinterState expectedPrinter, CashDrawerState expectedDrawer)
    {
        var configuration = ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = printer.ToString(),
            ["Hardware:CashDrawer:Enabled"] = drawer.ToString(),
            ["Hardware:CashDrawer:Connection"] = connection.ToString(),
        });
        using var provider = ServiceFactory.Build(configuration);

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.ReceiptPrinter.ShouldBe(expectedPrinter);
        profile.CashDrawer.ShouldBe(expectedDrawer);
        profile.CashDrawerConnection.ShouldBe(connection);
    }

    [Fact]
    public void Misconfigured_drawer_logs_one_warning_and_does_not_throw()
    {
        var logs = new CapturingLoggerProvider();
        var configuration = ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "false",
            ["Hardware:CashDrawer:Enabled"] = "true",
        });
        using var provider = ServiceFactory.Build(configuration, logs: logs);

        provider.GetRequiredService<IHardwareProfile>().CashDrawer.ShouldBe(CashDrawerState.Misconfigured);

        logs.Entries.Count(e => e.Level == LogLevel.Warning && e.Message.Contains("Misconfigured", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public void Reloading_the_machine_file_raises_Changed_and_updates_state()
    {
        var logs = new CapturingLoggerProvider();
        var file = _dir.Write("appsettings.machine.json", Machine(printer: false, drawer: false));
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        using var provider = ServiceFactory.Build(configuration, logs: logs);
        var profile = provider.GetRequiredService<IHardwareProfile>();
        var changes = 0;
        profile.Changed += (_, _) => changes++;

        File.WriteAllText(file, Machine(printer: true, drawer: true));
        configuration.Reload();

        changes.ShouldBe(1);
        profile.ReceiptPrinter.ShouldBe(ReceiptPrinterState.Enabled);
        profile.CashDrawer.ShouldBe(CashDrawerState.Enabled);

        // An identical reload (file watchers often fire twice) is not a change.
        configuration.Reload();
        changes.ShouldBe(1);

        File.WriteAllText(file, Machine(printer: false, drawer: true));
        configuration.Reload();
        changes.ShouldBe(2);
        profile.CashDrawer.ShouldBe(CashDrawerState.Misconfigured);
        logs.Entries.Count(e => e.Level == LogLevel.Warning).ShouldBe(1);
    }

    [Theory]
    [InlineData("""{ "Hardware": { "ReceiptPrinter": { "Enabled": false, "PaperWidthMm": 70 } } }""", "Hardware:ReceiptPrinter:PaperWidthMm")]
    [InlineData("""{ "Hardware": { "ReceiptPrinter": { "Enabled": false }, "CashDrawer": { "Connection": "Serial" } } }""", "Hardware:CashDrawer:Connection")]
    [InlineData("""{ "Hardware": { "ReceiptPrinter": { "Enabled": "maybe" } } }""", "Hardware:ReceiptPrinter:Enabled")]
    public void An_invalid_edit_keeps_the_last_good_state_and_warns(string invalidFile, string key)
    {
        var logs = new CapturingLoggerProvider();
        var file = _dir.Write("appsettings.machine.json", Machine(printer: true, drawer: false));
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        using var provider = ServiceFactory.Build(configuration, logs: logs);
        var profile = provider.GetRequiredService<IHardwareProfile>();

        // Another consumer holding the options monitor must not break the profile either.
        _ = provider.GetRequiredService<IOptionsMonitor<HardwareOptions>>().CurrentValue;
        var changes = 0;
        profile.Changed += (_, _) => changes++;

        File.WriteAllText(file, invalidFile);
        _ = Record.Exception(configuration.Reload); // the monitor's own callback may throw; the file watcher swallows it

        changes.ShouldBe(0);
        profile.ReceiptPrinter.ShouldBe(ReceiptPrinterState.Enabled);
        logs.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains(key, StringComparison.Ordinal));

        // Fixing the file applies again without a restart.
        File.WriteAllText(file, Machine(printer: false, drawer: false));
        configuration.Reload();

        changes.ShouldBe(1);
        profile.ReceiptPrinter.ShouldBe(ReceiptPrinterState.Disabled);
    }

    [Fact]
    public void A_profile_first_resolved_after_an_invalid_edit_starts_with_devices_disabled()
    {
        var logs = new CapturingLoggerProvider();
        var file = _dir.Write("appsettings.machine.json", """{ "Hardware": { "CashDrawer": { "Enabled": true, "Pin": 7 } } }""");
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        using var provider = ServiceFactory.Build(configuration, logs: logs);

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.ReceiptPrinter.ShouldBe(ReceiptPrinterState.Disabled);
        profile.CashDrawer.ShouldBe(CashDrawerState.Disabled);
        logs.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains("Hardware:CashDrawer:Pin", StringComparison.Ordinal));
    }

    private static string Machine(bool printer, bool drawer)
        => $$"""
           { "Hardware": { "ReceiptPrinter": { "Enabled": {{Json(printer)}} },
                           "CashDrawer": { "Enabled": {{Json(drawer)}}, "Connection": "ThroughReceiptPrinter" } } }
           """;

    private static string Json(bool value) => value ? "true" : "false";
}
