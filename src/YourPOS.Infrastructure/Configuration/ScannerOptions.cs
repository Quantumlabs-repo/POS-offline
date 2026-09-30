using Microsoft.Extensions.Options;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>Keyboard-wedge burst detector thresholds (ARCHITECTURE §11.5). Machine-local; tuned per scanner.</summary>
public sealed class ScannerOptions
{
    public const string SectionName = "Scanner";

    public int MinLength { get; set; } = 4;

    public int MaxInterKeyMs { get; set; } = 35;

    public int MaxBurstMs { get; set; } = 300;
}

internal sealed class ScannerOptionsValidator : IValidateOptions<ScannerOptions>
{
    public ValidateOptionsResult Validate(string? name, ScannerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        const string s = ScannerOptions.SectionName;

        if (options.MinLength is < 2 or > 128)
        {
            failures.Add(OptionsFailure.For($"{s}:MinLength", "must be between 2 and 128."));
        }

        if (options.MaxInterKeyMs is < 5 or > 500)
        {
            failures.Add(OptionsFailure.For($"{s}:MaxInterKeyMs", "must be between 5 and 500."));
        }

        if (options.MaxBurstMs is < 20 or > 10_000)
        {
            failures.Add(OptionsFailure.For($"{s}:MaxBurstMs", "must be between 20 and 10000."));
        }
        else if (options.MaxBurstMs < options.MaxInterKeyMs)
        {
            failures.Add(OptionsFailure.For($"{s}:MaxBurstMs", "must not be less than MaxInterKeyMs."));
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
