using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Configuration;

public sealed class OptionsValidationTests
{
    [Fact]
    public void Defaults_are_valid_and_match_the_specification()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config());

        var db = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        db.Host.ShouldBe("localhost");
        db.Port.ShouldBe(5432);
        db.Database.ShouldBe("yourpos");
        db.Username.ShouldBe("yourpos_app");

        var hw = provider.GetRequiredService<IOptions<HardwareOptions>>().Value;
        hw.ReceiptPrinter.Enabled.ShouldBeFalse();
        hw.ReceiptPrinter.PaperWidthMm.ShouldBe(80);
        hw.CashDrawer.Enabled.ShouldBeFalse();
        hw.CashDrawer.Connection.ShouldBe(CashDrawerConnection.ThroughReceiptPrinter);

        var scanner = provider.GetRequiredService<IOptions<ScannerOptions>>().Value;
        (scanner.MinLength, scanner.MaxInterKeyMs, scanner.MaxBurstMs).ShouldBe((4, 35, 300));

        var logging = provider.GetRequiredService<IOptions<LoggingOptions>>().Value;
        (logging.RetainedFileCountLimit, logging.FileSizeLimitMb).ShouldBe((30, 20));

        provider.GetRequiredService<IOptions<LicenseOptions>>().Value.CheckIntervalMinutes.ShouldBe(5);
        provider.GetRequiredService<IOptions<BackupOptions>>().Value.DailyAt.ShouldBe("23:00");
    }

    [Theory]
    [InlineData("Database:Port", "0", "Database:Port")]
    [InlineData("Database:Port", "70000", "Database:Port")]
    [InlineData("Hardware:ReceiptPrinter:PaperWidthMm", "70", "Hardware:ReceiptPrinter:PaperWidthMm")]
    [InlineData("Hardware:CashDrawer:Pin", "3", "Hardware:CashDrawer:Pin")]
    [InlineData("Scanner:MaxInterKeyMs", "1", "Scanner:MaxInterKeyMs")]
    [InlineData("Backup:DailyAt", "25:99", "Backup:DailyAt")]
    [InlineData("Logging:MinimumLevel", "Loud", "Logging:MinimumLevel")]
    [InlineData("Licensing:CheckIntervalMinutes", "0", "Licensing:CheckIntervalMinutes")]
    public void Invalid_values_fail_validation_naming_the_key(string key, string value, string expectedKey)
    {
        var ex = Should.Throw<OptionsValidationException>(() => ResolveAll(new() { [key] = value }));

        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain(expectedKey);
        ex.Message.ShouldNotContain($"'{value}'");
    }

    [Theory]
    [InlineData("Database:Port", "abc")]
    [InlineData("Hardware:CashDrawer:Connection", "Serial")]
    [InlineData("Hardware:ReceiptPrinter:Enabled", "maybe")]
    [InlineData("Scanner:MinLength", "four")]
    public void Values_of_the_wrong_type_fail_as_options_validation_naming_the_key(string key, string value)
    {
        // A binder type error must reach the configuration error screen (exit code 2), not a generic startup failure.
        var ex = Should.Throw<OptionsValidationException>(() => ResolveAll(new() { [key] = value }));

        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain(key);
        ex.Message.ShouldNotContain(value);
    }

    [Fact]
    public void Both_devices_disabled_with_null_names_is_valid()
    {
        Should.NotThrow(() => ResolveAll(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "false",
            ["Hardware:ReceiptPrinter:PrinterName"] = null,
            ["Hardware:CashDrawer:Enabled"] = "false",
            ["Hardware:CashDrawer:DirectPortName"] = null,
        }));
    }

    [Fact]
    public void Drawer_through_disabled_printer_passes_validation()
    {
        // U10 rule 3: a hand-edited file in this state must start; the profile reports Misconfigured instead.
        Should.NotThrow(() => ResolveAll(new()
        {
            ["Hardware:ReceiptPrinter:Enabled"] = "false",
            ["Hardware:CashDrawer:Enabled"] = "true",
            ["Hardware:CashDrawer:Connection"] = "ThroughReceiptPrinter",
        }));
    }

    [Fact]
    public async Task ValidateOnStart_fails_host_start_for_invalid_options()
    {
        var builder = NewHostBuilder(Environments.Development, new() { ["Database:Port"] = "-1" });
        using var host = builder.Build();

        var ex = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain("Database:Port");
    }

    [Fact]
    public async Task Development_host_with_defaults_starts()
    {
        using var host = NewHostBuilder(Environments.Development, []).Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    internal static HostApplicationBuilder NewHostBuilder(string environment, Dictionary<string, string?> values)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(values);
        builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
        return builder;
    }

    private static void ResolveAll(Dictionary<string, string?> values)
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(values));
        _ = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<HardwareOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<ScannerOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<BackupOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<LoggingOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<LicenseOptions>>().Value;
    }
}
