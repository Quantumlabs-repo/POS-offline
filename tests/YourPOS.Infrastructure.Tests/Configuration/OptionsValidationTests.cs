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
        db.MaxPoolSize.ShouldBe(8);
        db.MaxPoolSize.ShouldBeLessThan(DatabaseOptions.ApplicationRoleConnectionLimit);
        (db.LockTimeoutSeconds, db.IdleInTransactionTimeoutSeconds).ShouldBe((5, 60));

        var hw = new HardwareOptions();
        hw.ReceiptPrinter.Enabled.ShouldBeFalse();
        hw.ReceiptPrinter.PaperWidthMm.ShouldBe(80);
        hw.CashDrawer.Enabled.ShouldBeFalse();
        hw.CashDrawer.Connection.ShouldBe(CashDrawerConnection.ThroughReceiptPrinter);
        provider.GetRequiredService<IHardwareProfile>().ReceiptPrinter.ShouldBe(HardwareCapability.Disabled);
        provider.GetRequiredService<IHardwareProfile>().CashDrawer.ShouldBe(HardwareCapability.Disabled);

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
    [InlineData("Database:MaxPoolSize", "0", "Database:MaxPoolSize")]
    [InlineData("Database:MaxPoolSize", "10", "Database:MaxPoolSize")]
    [InlineData("Database:MaxPoolSize", "20", "Database:MaxPoolSize")]
    [InlineData("Database:LockTimeoutSeconds", "0", "Database:LockTimeoutSeconds")]
    [InlineData("Database:LockTimeoutSeconds", "30", "Database:LockTimeoutSeconds")]
    [InlineData("Database:IdleInTransactionTimeoutSeconds", "0", "Database:IdleInTransactionTimeoutSeconds")]
    [InlineData("Database:IdleInTransactionTimeoutSeconds", "3601", "Database:IdleInTransactionTimeoutSeconds")]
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

    [Fact]
    public void Pool_size_just_below_the_app_role_connection_limit_is_accepted()
    {
        // roles-bootstrap.sql: yourpos_app CONNECTION LIMIT 10; one slot stays free for the headless backup process.
        DatabaseOptions.ApplicationRoleConnectionLimit.ShouldBe(10);
        Should.NotThrow(() => ResolveAll(new() { ["Database:MaxPoolSize"] = "9" }));
    }

    [Fact]
    public void Shipped_appsettings_database_section_is_valid()
    {
        var file = Path.Combine(RepositoryRoot(), "src", "YourPOS.Desktop", "appsettings.json");
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        var options = new DatabaseOptions();
        configuration.GetSection(DatabaseOptions.SectionName).Bind(options);

        new DatabaseOptionsValidator().Validate(null, options).Succeeded.ShouldBeTrue();
        options.MaxPoolSize.ShouldBeLessThan(DatabaseOptions.ApplicationRoleConnectionLimit);
    }

    [Theory]
    [InlineData("Database:Port", "abc")]
    [InlineData("Scanner:MinLength", "four")]
    public void Values_of_the_wrong_type_fail_as_options_validation_naming_the_key(string key, string value)
    {
        // A binder type error must reach the configuration error screen (exit code 2), not a generic startup failure.
        var ex = Should.Throw<OptionsValidationException>(() => ResolveAll(new() { [key] = value }));

        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain(key);
        ex.Message.ShouldNotContain(value);
    }

    [Fact]
    public void Hardware_is_not_a_validated_options_type()
    {
        // U15: optional capability configuration is never validated on start (see HardwareStartupIsolationTests).
        using var provider = ServiceFactory.Build(ServiceFactory.Config());

        provider.GetServices<IValidateOptions<HardwareOptions>>().ShouldBeEmpty();
        provider.GetService<IOptionsChangeTokenSource<HardwareOptions>>().ShouldBeNull();
    }

    [Theory]
    [InlineData("Hardware:CashDrawer:Pin", "7")]
    [InlineData("Hardware:CashDrawer:Connection", "Serial")]
    [InlineData("Hardware:ReceiptPrinter:Enabled", "maybe")]
    [InlineData("Scanner:MaxInterKeyMs", "1")]
    public async Task Optional_capability_settings_never_fail_host_start(string key, string value)
    {
        using var host = NewHostBuilder(Environments.Development, new() { ["Hardware:CashDrawer:Enabled"] = "true", [key] = value }).Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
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

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "YourPOS.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("YourPOS.sln not found above the test output directory.");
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
        _ = provider.GetRequiredService<IOptions<ScannerOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<BackupOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<LoggingOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<LicenseOptions>>().Value;
    }
}
