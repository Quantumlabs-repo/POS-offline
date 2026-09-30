using Microsoft.Extensions.Options;
using Serilog.Events;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// File-log settings (ARCHITECTURE §14, SECURITY.md §12). Section <c>Logging</c>; the Microsoft <c>Logging:LogLevel</c>
/// keys are not used because Serilog replaces the default providers. <see cref="MinimumLevel"/> is applied live when
/// the machine file changes.
/// </summary>
public sealed class LoggingOptions
{
    public const string SectionName = "Logging";

    /// <summary>Verbose, Debug, Information, Warning, Error or Fatal.</summary>
    public string MinimumLevel { get; set; } = "Information";

    public int RetainedFileCountLimit { get; set; } = 30;

    public int FileSizeLimitMb { get; set; } = 20;

    /// <summary>Per-source minimum levels, for example <c>"Microsoft": "Warning"</c>.</summary>
    public Dictionary<string, string> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal LogEventLevel ParsedMinimumLevel
        => Enum.TryParse<LogEventLevel>(MinimumLevel, ignoreCase: true, out var level) ? level : LogEventLevel.Information;
}

internal sealed class LoggingOptionsValidator : IValidateOptions<LoggingOptions>
{
    public ValidateOptionsResult Validate(string? name, LoggingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        const string s = LoggingOptions.SectionName;

        if (!IsLevel(options.MinimumLevel))
        {
            failures.Add(OptionsFailure.For($"{s}:MinimumLevel", "must be Verbose, Debug, Information, Warning, Error or Fatal."));
        }

        if (options.RetainedFileCountLimit is < 1 or > 365)
        {
            failures.Add(OptionsFailure.For($"{s}:RetainedFileCountLimit", "must be between 1 and 365."));
        }

        if (options.FileSizeLimitMb is < 1 or > 1024)
        {
            failures.Add(OptionsFailure.For($"{s}:FileSizeLimitMb", "must be between 1 and 1024."));
        }

        foreach (var (source, level) in options.Overrides ?? [])
        {
            if (string.IsNullOrWhiteSpace(source) || !IsLevel(level))
            {
                failures.Add(OptionsFailure.For($"{s}:Overrides:{source}", "must be a valid log level."));
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsLevel(string? value)
        => !string.IsNullOrWhiteSpace(value)
           && !int.TryParse(value, out _)
           && Enum.TryParse<LogEventLevel>(value, ignoreCase: true, out _);
}
