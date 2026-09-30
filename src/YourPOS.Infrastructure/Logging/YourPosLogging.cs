using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Logging;

/// <summary>
/// Serilog configuration (ARCHITECTURE §14, SECURITY.md §12). <see cref="ConfigureCore"/> holds the level, enrichers and
/// redaction shared with tests; <see cref="ConfigureSinks"/> adds the rolling compact-JSON file and, in Development only,
/// the debug sink. No remote sink exists.
/// </summary>
public static class YourPosLogging
{
    public const string AppVersionProperty = "AppVersion";

    /// <summary>Sources kept quiet unless the machine file overrides them (EF SQL logging stays at Warning, §14).</summary>
    internal static readonly IReadOnlyDictionary<string, LogEventLevel> DefaultOverrides = new Dictionary<string, LogEventLevel>
    {
        ["Microsoft"] = LogEventLevel.Warning,
        ["System"] = LogEventLevel.Warning,
        ["Npgsql"] = LogEventLevel.Warning,
    };

    public static string AppVersion { get; } = ResolveAppVersion();

    internal static void Configure(LoggerConfiguration configuration, IServiceProvider services, IHostEnvironment environment, YourPosPaths paths)
    {
        var options = TryGetOptions(services, out var monitor);
        var levelSwitch = new LoggingLevelSwitch(options.ParsedMinimumLevel);

        // Live level changes from appsettings.machine.json. Invalid edits never reach OnChange (validation fails first),
        // so the previous level stays in force.
        monitor?.OnChange(changed => levelSwitch.MinimumLevel = changed.ParsedMinimumLevel);

        ConfigureCore(configuration, levelSwitch, options, services);
        ConfigureSinks(configuration, environment, paths, options);
    }

    public static LoggerConfiguration ConfigureCore(
        LoggerConfiguration configuration, LoggingLevelSwitch levelSwitch, LoggingOptions options, IServiceProvider? services)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(levelSwitch);
        ArgumentNullException.ThrowIfNull(options);

        configuration.MinimumLevel.ControlledBy(levelSwitch);
        foreach (var (source, level) in MergedOverrides(options))
        {
            configuration.MinimumLevel.Override(source, level);
        }

        configuration
            .Destructure.With(new SensitiveDataDestructuringPolicy())
            .Enrich.FromLogContext() // CorrelationId and Command pushed as MEL scopes by CorrelationBehavior
            .Enrich.WithMachineName()
            .Enrich.WithProperty(AppVersionProperty, AppVersion);

        if (services is not null)
        {
            configuration.Enrich.With(new CurrentUserIdEnricher(services));
        }

        // Must stay the last enricher so it sees every property added before it.
        return configuration.Enrich.With(new SensitivePropertyRedactionEnricher());
    }

    internal static void ConfigureSinks(LoggerConfiguration configuration, IHostEnvironment environment, YourPosPaths paths, LoggingOptions options)
    {
        configuration.WriteTo.File(
            new CompactJsonFormatter(),
            paths.LogFilePathTemplate,
            fileSizeLimitBytes: options.FileSizeLimitMb * 1024L * 1024L,
            buffered: true,
            flushToDiskInterval: TimeSpan.FromSeconds(2),
            rollingInterval: RollingInterval.Day,
            rollOnFileSizeLimit: true,
            retainedFileCountLimit: options.RetainedFileCountLimit);

        if (environment.IsDevelopment())
        {
            configuration.WriteTo.Debug(formatProvider: System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static Dictionary<string, LogEventLevel> MergedOverrides(LoggingOptions options)
    {
        var merged = new Dictionary<string, LogEventLevel>(DefaultOverrides, StringComparer.OrdinalIgnoreCase);
        foreach (var (source, level) in options.Overrides ?? [])
        {
            if (!string.IsNullOrWhiteSpace(source) && Enum.TryParse<LogEventLevel>(level, ignoreCase: true, out var parsed))
            {
                merged[source] = parsed;
            }
        }

        return merged;
    }

    /// <summary>
    /// Invalid logging options must not stop the logger itself: the options failure is reported by ValidateOnStart and
    /// logged with the default settings.
    /// </summary>
    private static LoggingOptions TryGetOptions(IServiceProvider services, out IOptionsMonitor<LoggingOptions>? monitor)
    {
        monitor = services.GetService<IOptionsMonitor<LoggingOptions>>();
        try
        {
            return monitor?.CurrentValue ?? new LoggingOptions();
        }
        catch (OptionsValidationException)
        {
            return new LoggingOptions();
        }
    }

    private static string ResolveAppVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(YourPosLogging).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
               ?? assembly.GetName().Version?.ToString()
               ?? "0.0.0";
    }
}
