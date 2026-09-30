using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YourPOS.Application;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Messaging;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Hardware;

/// <summary>
/// U15 regression tests: malformed printer/drawer configuration can never prevent application startup. Each test builds
/// the host the way <c>CompositionRoot</c> does (real configuration layering from files, Application + Infrastructure,
/// options validated on start) and starts it; critical configuration still fails startup.
/// </summary>
[Collection(SerilogGlobalStateCollection.Name)]
public sealed class HardwareStartupIsolationTests : IDisposable
{
    private readonly TempDirectory _install = new();
    private readonly TempDirectory _data = new();

    public void Dispose()
    {
        _install.Dispose();
        _data.Dispose();
    }

    public static TheoryData<string, HardwareCapabilityState, HardwareCapabilityState> MalformedMachineFiles => new()
    {
        // Out-of-range and missing values on enabled devices.
        { """{ "Hardware": { "CashDrawer": { "Enabled": true, "Connection": "Direct", "DirectPortName": "COM3", "Pin": 7 } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "CashDrawer": { "Enabled": true, "Connection": "Direct", "DirectPortName": "COM3", "PulseOnMs": 9999 } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "CashDrawer": { "Enabled": true, "Connection": "Direct" } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80", "PaperWidthMm": 70 } } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Disabled },
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": true } } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Disabled },

        // Values of the wrong type (binder errors).
        { """{ "Hardware": { "CashDrawer": { "Enabled": true, "Connection": "Serial" } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "CashDrawer": { "Enabled": "maybe" } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80", "PaperWidthMm": "wide" } } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Disabled },

        // Contradiction and dependency.
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": false }, "CashDrawer": { "Enabled": true, "Connection": "ThroughReceiptPrinter" } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PaperWidthMm": 70 }, "CashDrawer": { "Enabled": true } } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Unavailable },

        // Unparseable file content.
        { """{ "Hardware": { "CashDrawer": { "Enabled": true, "Pin": """, HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.ConfigurationError },
        { "not json at all", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": 5 }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.Disabled },
        { "", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.ConfigurationError },

        // Wrong JSON shapes the binder would silently ignore.
        { """{ "Hardware": { "ReceiptPrinter": "x" } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Disabled },
        { """{ "Hardware": { "CashDrawer": { "Enabled": null } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "CashDrawer": { "Enabled": [true] } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.ConfigurationError },
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80", "PaperWidthMm": { "a": 1 } } } }""", HardwareCapabilityState.ConfigurationError, HardwareCapabilityState.Disabled },

        // A disabled device with garbage settings stays silently disabled.
        { """{ "Hardware": { "ReceiptPrinter": { "Enabled": false, "PaperWidthMm": { "a": 1 } }, "CashDrawer": { "Pin": "x" } } }""", HardwareCapabilityState.Disabled, HardwareCapabilityState.Disabled },
    };

    [Theory]
    [MemberData(nameof(MalformedMachineFiles))]
    public async Task Malformed_hardware_configuration_never_prevents_startup(
        string machineFile, HardwareCapabilityState expectedPrinter, HardwareCapabilityState expectedDrawer)
    {
        _data.Write("config/appsettings.machine.json", machineFile);

        using var host = BuildHost();
        await host.StartAsync(TestContext.Current.CancellationToken);

        // The core is usable: the dispatcher resolves and the hardware profile reports per-device states.
        using (var scope = host.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IDispatcher>().ShouldNotBeNull();
        }

        var profile = host.Services.GetRequiredService<IHardwareProfile>();
        profile.ReceiptPrinter.State.ShouldBe(expectedPrinter);
        profile.CashDrawer.State.ShouldBe(expectedDrawer);

        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task An_invalid_drawer_pin_starts_normally_with_the_drawer_in_ConfigurationError()
    {
        _data.Write("config/appsettings.machine.json", """
            { "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80" },
                            "CashDrawer": { "Enabled": true, "Connection": "ThroughReceiptPrinter", "Pin": 7 } } }
            """);
        var logs = new CapturingLoggerProvider();

        using var host = BuildHost(logs);
        await host.StartAsync(TestContext.Current.CancellationToken);

        var profile = host.Services.GetRequiredService<IHardwareProfile>();
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);
        profile.CashDrawer.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.InvalidSettings));
        logs.Entries.ShouldContain(e => e.Level == LogLevel.Warning && e.Message.Contains("Hardware:CashDrawer:Pin", StringComparison.Ordinal));
        logs.Entries.ShouldNotContain(e => e.Level >= LogLevel.Error);

        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_machine_file_broken_while_running_is_reported_and_a_fix_recovers_without_restart()
    {
        var machine = _data.Write("config/appsettings.machine.json", """
            { "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80" } } }
            """);
        using var host = BuildHost();
        await host.StartAsync(TestContext.Current.CancellationToken);
        var profile = host.Services.GetRequiredService<IHardwareProfile>();
        var configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);

        File.WriteAllText(machine, """{ "Hardware": { "ReceiptPrinter": """);
        Should.NotThrow(configuration.Reload);
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.SettingsFileUnreadable));

        File.WriteAllText(machine, """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80" } } }""");
        configuration.Reload();
        profile.ReceiptPrinter.ShouldBe(HardwareCapability.Ready);

        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")] // skipped on Windows below; the ACL case is a [Win] check
    public async Task An_unopenable_machine_file_never_prevents_startup_and_deleting_it_clears_the_status()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            Assert.Skip("Needs POSIX permissions and a non-root user to make the file unopenable.");
        }

        var machine = _data.Write("config/appsettings.machine.json", """{ "Hardware": { "ReceiptPrinter": { "Enabled": true, "PrinterName": "POS-80" } } }""");
        File.SetUnixFileMode(machine, UnixFileMode.None);
        try
        {
            using var host = BuildHost();
            await host.StartAsync(TestContext.Current.CancellationToken);

            var profile = host.Services.GetRequiredService<IHardwareProfile>();
            profile.ReceiptPrinter.ShouldBe(HardwareCapability.ConfigurationError(HardwareIssue.SettingsFileUnreadable));

            // A missing machine file is valid (defaults), so deleting the unreadable one clears the warning.
            File.Delete(machine);
            ((IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>()).Reload();
            profile.ReceiptPrinter.ShouldBe(HardwareCapability.Disabled);

            await host.StopAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            if (File.Exists(machine))
            {
                File.SetUnixFileMode(machine, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
    }

    [Theory]
    [InlineData("""{ "Logging": { "MinimumLevel": "Loud" } }""", "Logging:MinimumLevel")]
    [InlineData("""{ "Backup": { "DailyAt": "25:99" } }""", "Backup:DailyAt")]
    public async Task Critical_sections_of_the_machine_file_still_fail_startup(string machineFile, string key)
    {
        // U15 split: Logging and Backup are critical configuration (documented in ARCHITECTURE §12).
        _data.Write("config/appsettings.machine.json", machineFile);

        using var host = BuildHost();

        var ex = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain(key);
    }

    [Fact]
    public async Task Invalid_scanner_tuning_never_prevents_startup()
    {
        _data.Write("config/appsettings.machine.json", """{ "Scanner": { "MaxInterKeyMs": 1 } }""");

        using var host = BuildHost();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Critical_database_configuration_still_fails_startup()
    {
        _data.Write("config/connection.json", """{ "Database": { "Port": 0 } }""");

        using var host = BuildHost();

        var ex = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain("Database:Port");
    }

    [Fact]
    public void An_unreadable_connection_file_is_critical_and_still_fails()
    {
        _data.Write("config/connection.json", """{ "Database": { "Port": """);

        Should.Throw<InvalidDataException>(() => BuildHost());
    }

    private IHost BuildHost(CapturingLoggerProvider? logs = null)
    {
        _install.Write("appsettings.Development.json", $$"""{ "Paths": { "DataRoot": "{{_data.Path.Replace("\\", "\\\\", StringComparison.Ordinal)}}" } }""");

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        var status = new MachineSettingsFileStatus();
        YourPosConfigurationSources.Apply(builder.Configuration, builder.Environment, _install.Path, status);
        builder.Services.AddSingleton(status);
        if (logs is null)
        {
            builder.AddYourPosLogging(); // the real Serilog path, as CompositionRoot does
        }
        else
        {
            builder.Logging.AddProvider(logs);
        }

        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
        return builder.Build();
    }
}
