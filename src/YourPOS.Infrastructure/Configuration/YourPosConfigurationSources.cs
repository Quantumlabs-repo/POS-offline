using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// The configuration layering of ARCHITECTURE §12, lowest to highest precedence:
/// shipped <c>appsettings.json</c> (next to the executable) → <c>appsettings.Development.json</c> (Development only)
/// → <c>config\connection.json</c> (optional) → <c>config\appsettings.machine.json</c> (optional, reload on change).
/// All other sources (environment variables, command line, content-root files) are removed: customer machines have
/// no environment-based switching, and no secret is ever read from configuration.
/// </summary>
public static class YourPosConfigurationSources
{
    public const string ShippedFileName = "appsettings.json";
    public const string DevelopmentFileName = "appsettings.Development.json";

    /// <summary>The only section <c>config\connection.json</c> may set (installer-owned; Users: Read).</summary>
    public static IReadOnlyList<string> ConnectionFileSections { get; } = [DatabaseOptions.SectionName];

    /// <summary>
    /// The only sections <c>config\appsettings.machine.json</c> may set (Users: Modify, SECURITY.md §10). Any other key in
    /// that file (for example <c>Database</c> or <c>Licensing</c>) is ignored. Later phases add their machine sections here.
    /// </summary>
    public static IReadOnlyList<string> MachineFileSections { get; } =
    [
        HardwareOptions.SectionName,
        ScannerOptions.SectionName,
        BackupOptions.SectionName,
        LoggingOptions.SectionName,
    ];

    /// <summary>
    /// Adds the layers. A malformed shipped, Development or <c>connection.json</c> file is critical configuration and
    /// fails startup (exit code 2). A malformed <c>appsettings.machine.json</c> is optional-capability configuration
    /// (U15): it is recorded in <paramref name="machineFileStatus"/> and ignored, so the POS starts with defaults.
    /// </summary>
    public static YourPosPaths Apply(
        IConfigurationManager configuration, IHostEnvironment environment, string baseDirectory, MachineSettingsFileStatus machineFileStatus)
    {
        ArgumentNullException.ThrowIfNull(machineFileStatus);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        configuration.Sources.Clear();
        configuration.AddJsonFile(Path.GetFullPath(Path.Combine(baseDirectory, ShippedFileName)), optional: true, reloadOnChange: false);

        if (environment.IsDevelopment())
        {
            configuration.AddJsonFile(Path.GetFullPath(Path.Combine(baseDirectory, DevelopmentFileName)), optional: true, reloadOnChange: false);
        }

        // Paths:DataRoot can only come from the Development file, so the root is known before the machine files are added.
        var paths = YourPosPaths.Resolve(environment, configuration);
        AddFilteredJsonFile(configuration, paths.ConnectionFile, ConnectionFileSections, reloadOnChange: false, tolerate: null);
        AddFilteredJsonFile(configuration, paths.MachineSettingsFile, MachineFileSections, reloadOnChange: true, tolerate: machineFileStatus);
        return paths;
    }

    private static void AddFilteredJsonFile(
        IConfigurationBuilder configuration, string path, IReadOnlyCollection<string> allowedSections, bool reloadOnChange,
        MachineSettingsFileStatus? tolerate)
    {
        var source = new SectionFilteredJsonConfigurationSource
        {
            Path = path,
            Optional = true,
            ReloadOnChange = reloadOnChange,
            AllowedSections = allowedSections,
            TolerateParseErrors = tolerate,
        };
        source.ResolveFileProvider();
        configuration.Add(source);
    }
}
