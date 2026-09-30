using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Hardware;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Hardware;

public sealed class HardwareProfileTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData(false, false, CashDrawerConnection.ThroughReceiptPrinter, HardwareCapabilityState.Disabled, HardwareCapabilityState.Disabled)]
    [InlineData(true, false, CashDrawerConnection.ThroughReceiptPrinter, HardwareCapabilityState.Ready, HardwareCapabilityState.Disabled)]
    [InlineData(false, true, CashDrawerConnection.Direct, HardwareCapabilityState.Disabled, HardwareCapabilityState.Ready)]
    [InlineData(true, true, CashDrawerConnection.ThroughReceiptPrinter, HardwareCapabilityState.Ready, HardwareCapabilityState.Ready)]
    [InlineData(false, true, CashDrawerConnection.ThroughReceiptPrinter, HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError)]
    public void Effective_states_follow_U10(
        bool printer, bool drawer, CashDrawerConnection connection, HardwareCapabilityState expectedPrinter, HardwareCapabilityState expectedDrawer)
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = printer.ToString(),
            ["Hardware:ReceiptPrinter:PrinterName"] = "POS-80",
            ["Hardware:CashDrawer:Enabled"] = drawer.ToString(),
            ["Hardware:CashDrawer:Connection"] = connection.ToString(),
            ["Hardware:CashDrawer:DirectPortName"] = "COM3",
        }));

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.ReceiptPrinter.State.ShouldBe(expectedPrinter);
        profile.CashDrawer.State.ShouldBe(expectedDrawer);
        profile.CashDrawerConnection.ShouldBe(connection);
    }

    [Fact]
    public void An_invalid_drawer_pin_disables_only_the_drawer_and_warns_once_without_the_value()
    {
        var logs = new CapturingLoggerProvider();
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "true",
            ["Hardware:ReceiptPrinter:PrinterName"] = "POS-80",
            ["Hardware:CashDrawer:Enabled"] = "true",
            ["Hardware:CashDrawer:Pin"] = "7",
        }), logs: logs);

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.CashDrawer.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings));
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);
        var warning = logs.Entries.Where(e => e.Level == LogLevel.Warning).ShouldHaveSingleItem();
        warning.Message.ShouldContain("Hardware:CashDrawer:Pin");
        warning.Message.ShouldNotContain("7 ");
    }

    [Theory]
    [InlineData("Hardware:ReceiptPrinter:PaperWidthMm", "70")]
    [InlineData("Hardware:ReceiptPrinter:PrinterName", "")]
    [InlineData("Hardware:ReceiptPrinter:Enabled", "maybe")]
    public void An_invalid_printer_setting_is_a_printer_ConfigurationError(string key, string value)
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "true",
            ["Hardware:ReceiptPrinter:PrinterName"] = "POS-80",
            [key] = value,
        }));

        provider.GetRequiredService<IHardwareProfile>().ReceiptPrinter
            .ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings));
    }

    [Fact]
    public void A_disabled_device_ignores_its_invalid_settings_and_logs_no_warning()
    {
        var logs = new CapturingLoggerProvider();
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "false",
            ["Hardware:ReceiptPrinter:PaperWidthMm"] = "wide",
            ["Hardware:CashDrawer:Enabled"] = "false",
            ["Hardware:CashDrawer:Pin"] = "7",
            ["Hardware:CashDrawer:Connection"] = "Serial",
        }), logs: logs);

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Disabled);
        profile.CashDrawer.ShouldBe(HardwareCapability.Disabled);
        logs.Entries.ShouldNotContain(e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public void Device_availability_reports_move_between_Ready_and_Unavailable()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "true",
            ["Hardware:ReceiptPrinter:PrinterName"] = "POS-80",
            ["Hardware:CashDrawer:Enabled"] = "true",
        }));
        var profile = provider.GetRequiredService<HardwareProfile>();
        var changes = 0;
        profile.Changed += (_, _) => changes++;

        profile.ReportResponding(HardwareDevice.ReceiptPrinter, responding: false);

        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Unavailable(HardwareIssue.DeviceNotResponding));
        profile.CashDrawer.ShouldBe(HardwareCapability.Unavailable(HardwareIssue.ReceiptPrinterNotReady));
        changes.ShouldBe(1);

        profile.ReportResponding(HardwareDevice.ReceiptPrinter, responding: false);
        changes.ShouldBe(1);

        profile.ReportResponding(HardwareDevice.ReceiptPrinter, responding: true);
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);
        profile.CashDrawer.ShouldBe(HardwareCapability.Ready);
        changes.ShouldBe(2);
    }

    [Fact]
    public void A_throwing_Changed_subscriber_is_logged_and_does_not_stop_the_others()
    {
        var logs = new CapturingLoggerProvider();
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "true",
            ["Hardware:ReceiptPrinter:PrinterName"] = "POS-80",
        }), logs: logs);
        var profile = provider.GetRequiredService<HardwareProfile>();
        var notified = 0;
        profile.Changed += (_, _) => throw new InvalidOperationException("subscriber bug");
        profile.Changed += (_, _) => notified++;

        Should.NotThrow(() => profile.ReportResponding(HardwareDevice.ReceiptPrinter, responding: false));

        notified.ShouldBe(1);
        profile.ReceiptPrinter.State.ShouldBe(HardwareCapabilityState.Unavailable);
        logs.Entries.ShouldContain(e => e.Level == LogLevel.Error);
    }

    [Fact]
    public void An_undefined_connection_value_is_reported_as_the_default()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(new()
        {
            ["Hardware:CashDrawer:Enabled"] = "true",
            ["Hardware:CashDrawer:Connection"] = "7",
        }));

        var profile = provider.GetRequiredService<IHardwareProfile>();

        profile.CashDrawer.State.ShouldBe(HardwareCapabilityState.ConfigurationError);
        profile.CashDrawerConnection.ShouldBe(CashDrawerConnection.ThroughReceiptPrinter);
    }

    [Fact]
    public void Reloading_the_machine_file_raises_Changed_once_per_distinct_change()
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
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);
        profile.CashDrawer.ShouldBe(HardwareCapability.Ready);

        // An identical reload (file watchers often fire twice) is not a change.
        configuration.Reload();
        changes.ShouldBe(1);

        File.WriteAllText(file, Machine(printer: false, drawer: true));
        configuration.Reload();
        changes.ShouldBe(2);
        profile.CashDrawer.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.DrawerRequiresPrinter));
        logs.Entries.Count(e => e.Level == LogLevel.Warning).ShouldBe(1);
    }

    [Fact]
    public void An_invalid_edit_while_running_disables_the_device_and_a_fix_restores_it_without_restart()
    {
        var file = _dir.Write("appsettings.machine.json", Machine(printer: true, drawer: true));
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        using var provider = ServiceFactory.Build(configuration);
        var profile = provider.GetRequiredService<IHardwareProfile>();

        File.WriteAllText(file, """
            { "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80" },
                            "CashDrawer": { "Enabled": true, "Pin": "two" } } }
            """);
        configuration.Reload();

        profile.CashDrawer.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings));
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);

        File.WriteAllText(file, Machine(printer: true, drawer: true));
        configuration.Reload();

        profile.CashDrawer.ShouldBe(HardwareCapability.Ready);
    }

    private static string Machine(bool printer, bool drawer)
        => $$"""
           { "Hardware": { "ReceiptPrinter": { "Enabled": {{Json(printer)}}, "PrinterName": "POS-80" },
                           "CashDrawer": { "Enabled": {{Json(drawer)}}, "Connection": "ThroughReceiptPrinter" } } }
           """;

    private static string Json(bool value) => value ? "true" : "false";
}
