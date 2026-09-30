using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Writable data locations (ARCHITECTURE §12, SECURITY.md §15). Production root is <c>%ProgramData%\YourPOS</c>.
/// The app never writes under its install directory. <c>Paths:DataRoot</c> overrides the root in Development only;
/// on non-Windows machines (development and tests only) the default is a per-user folder.
/// </summary>
public sealed class YourPosPaths
{
    public const string DataRootKey = "Paths:DataRoot";

    public YourPosPaths(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        DataRoot = Path.GetFullPath(dataRoot);
    }

    public string DataRoot { get; }

    public string ConfigDirectory => Path.Combine(DataRoot, "config");

    public string LogsDirectory => Path.Combine(DataRoot, "logs");

    public string BackupsDirectory => Path.Combine(DataRoot, "backups");

    public string LicenseDirectory => Path.Combine(DataRoot, "license");

    public string StateDirectory => Path.Combine(DataRoot, "state");

    /// <summary>Installer-written host/port/database (no secrets).</summary>
    public string ConnectionFile => Path.Combine(ConfigDirectory, "connection.json");

    /// <summary>Machine overrides (Hardware, Scanner, Backup, Logging level); reloaded on change.</summary>
    public string MachineSettingsFile => Path.Combine(ConfigDirectory, "appsettings.machine.json");

    /// <summary>Rolling log path template for Serilog (<c>yourpos-.log</c> → <c>yourpos-20260930.log</c>).</summary>
    public string LogFilePathTemplate => Path.Combine(LogsDirectory, "yourpos-.log");

    public static YourPosPaths Resolve(IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(configuration);

        if (environment.IsDevelopment())
        {
            var overrideRoot = configuration[DataRootKey];
            if (!string.IsNullOrWhiteSpace(overrideRoot))
            {
                return new YourPosPaths(Environment.ExpandEnvironmentVariables(overrideRoot));
            }
        }

        return new YourPosPaths(DefaultDataRoot());
    }

    private static string DefaultDataRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                "YourPOS");
        }

        // Linux/macOS are development and test hosts only (ROADMAP "Development environment reality").
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "YourPOS-dev");
    }
}
