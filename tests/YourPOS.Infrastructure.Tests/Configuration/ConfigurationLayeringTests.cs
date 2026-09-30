using Microsoft.Extensions.Configuration;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Configuration;

public sealed class ConfigurationLayeringTests : IDisposable
{
    private readonly TempDirectory _install = new();
    private readonly TempDirectory _data = new();

    public void Dispose()
    {
        _install.Dispose();
        _data.Dispose();
    }

    [Fact]
    public void Layers_apply_in_order_shipped_development_connection_machine()
    {
        _install.Write("appsettings.json", """
            { "Database": { "Host": "shipped", "Port": 5432, "Database": "shipped" },
              "Scanner": { "MinLength": 4, "MaxInterKeyMs": 35 }, "Logging": { "MinimumLevel": "Information" } }
            """);
        _install.Write("appsettings.Development.json", DevFile(extra: """, "Logging": { "MinimumLevel": "Debug" }, "Database": { "Database": "dev" }"""));
        _data.Write("config/connection.json", """{ "Database": { "Port": 5433, "Database": "fromconnection" } }""");
        _data.Write("config/appsettings.machine.json", """{ "Scanner": { "MinLength": 6 }, "Database": { "Database": "frommachine" } }""");

        var configuration = new ConfigurationManager();
        var paths = YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Development, _install.Path, new MachineSettingsFileStatus());

        paths.DataRoot.ShouldBe(Path.GetFullPath(_data.Path));
        configuration["Database:Host"].ShouldBe("shipped");
        configuration["Logging:MinimumLevel"].ShouldBe("Debug");
        configuration["Database:Port"].ShouldBe("5433");
        configuration["Scanner:MinLength"].ShouldBe("6");
        configuration["Scanner:MaxInterKeyMs"].ShouldBe("35");

        // The machine file (Users: Modify) cannot override the database target set by connection.json (SECURITY §10).
        configuration["Database:Database"].ShouldBe("fromconnection");
    }

    [Fact]
    public void Machine_and_connection_files_only_set_their_own_sections()
    {
        _install.Write("appsettings.json", """{ "Database": { "Host": "localhost" }, "Licensing": { "CheckIntervalMinutes": 5 } }""");
        _install.Write("appsettings.Development.json", DevFile());
        _data.Write("config/connection.json", """{ "Database": { "Port": 5433 }, "Hardware": { "ReceiptPrinter": { "Enabled": true } } }""");
        var machine = _data.Write("config/appsettings.machine.json", """
            { "Database": { "Host": "attacker.example" }, "Licensing": { "CheckIntervalMinutes": 60 },
              "Paths": { "DataRoot": "C:\\elsewhere" }, "Hardware": { "CashDrawer": { "Pin": 5 } } }
            """);

        var configuration = new ConfigurationManager();
        YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Development, _install.Path, new MachineSettingsFileStatus());

        configuration["Database:Port"].ShouldBe("5433");
        configuration["Hardware:ReceiptPrinter:Enabled"].ShouldBeNull();
        configuration["Database:Host"].ShouldBe("localhost");
        configuration["Licensing:CheckIntervalMinutes"].ShouldBe("5");
        configuration["Paths:DataRoot"].ShouldBe(_data.Path);
        configuration["Hardware:CashDrawer:Pin"].ShouldBe("5");

        // The filter also applies on reload.
        File.WriteAllText(machine, """{ "Database": { "Host": "attacker.example" }, "Scanner": { "MinLength": 7 } }""");
        ((IConfigurationRoot)configuration).Reload();

        configuration["Database:Host"].ShouldBe("localhost");
        configuration["Scanner:MinLength"].ShouldBe("7");
    }

    [Fact]
    public void Missing_optional_files_are_fine()
    {
        var configuration = new ConfigurationManager();

        var paths = YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Development, _install.Path, new MachineSettingsFileStatus());

        paths.ShouldNotBeNull();
        configuration["Database:Host"].ShouldBeNull();
    }

    [Fact]
    public void Default_host_sources_are_removed()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Database:Host"] = "from-env" });

        YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Production, _install.Path, new MachineSettingsFileStatus());

        configuration["Database:Host"].ShouldBeNull();
    }

    [Fact]
    public void Production_ignores_development_file_and_data_root_override()
    {
        _install.Write("appsettings.json", $$"""{ "Paths": { "DataRoot": "{{Escape(_data.Path)}}" }, "Scanner": { "MinLength": 4 } }""");
        _install.Write("appsettings.Development.json", DevFile(extra: """, "Scanner": { "MinLength": 9 }"""));

        var configuration = new ConfigurationManager();
        var paths = YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Production, _install.Path, new MachineSettingsFileStatus());

        configuration["Scanner:MinLength"].ShouldBe("4");
        paths.DataRoot.ShouldNotBe(Path.GetFullPath(_data.Path));
    }

    [Fact]
    public void Machine_file_changes_are_picked_up_on_reload()
    {
        _install.Write("appsettings.Development.json", DevFile());
        var machine = _data.Write("config/appsettings.machine.json", """{ "Scanner": { "MinLength": 6 } }""");
        var configuration = new ConfigurationManager();
        YourPosConfigurationSources.Apply(configuration, TestHostEnvironment.Development, _install.Path, new MachineSettingsFileStatus());

        File.WriteAllText(machine, """{ "Scanner": { "MinLength": 8 } }""");
        ((IConfigurationRoot)configuration).Reload();

        configuration["Scanner:MinLength"].ShouldBe("8");
    }

    [Fact]
    public void Paths_are_laid_out_under_the_data_root()
    {
        var paths = new YourPosPaths(_data.Path);

        paths.ConfigDirectory.ShouldBe(Path.Combine(paths.DataRoot, "config"));
        paths.LogsDirectory.ShouldBe(Path.Combine(paths.DataRoot, "logs"));
        paths.BackupsDirectory.ShouldBe(Path.Combine(paths.DataRoot, "backups"));
        paths.LicenseDirectory.ShouldBe(Path.Combine(paths.DataRoot, "license"));
        paths.StateDirectory.ShouldBe(Path.Combine(paths.DataRoot, "state"));
        paths.MachineSettingsFile.ShouldEndWith(Path.Combine("config", "appsettings.machine.json"));
        paths.ConnectionFile.ShouldEndWith(Path.Combine("config", "connection.json"));
        paths.DataRoot.ShouldNotStartWith(AppContext.BaseDirectory);
    }

    private string DevFile(string extra = "")
        => $$"""{ "Paths": { "DataRoot": "{{Escape(_data.Path)}}" }{{extra}} }""";

    private static string Escape(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
}
