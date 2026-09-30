using Microsoft.Extensions.Options;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>License re-evaluation settings (ARCHITECTURE §9.3: startup, periodically every 5 min, and after install).</summary>
public sealed class LicenseOptions
{
    public const string SectionName = "Licensing";

    public int CheckIntervalMinutes { get; set; } = 5;
}

internal sealed class LicenseOptionsValidator : IValidateOptions<LicenseOptions>
{
    public ValidateOptionsResult Validate(string? name, LicenseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.CheckIntervalMinutes is < 1 or > 60
            ? ValidateOptionsResult.Fail(OptionsFailure.For($"{LicenseOptions.SectionName}:CheckIntervalMinutes", "must be between 1 and 60."))
            : ValidateOptionsResult.Success;
    }
}
