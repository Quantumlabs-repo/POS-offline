using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Infrastructure.Configuration;

namespace YourPOS.Infrastructure.Licensing;

/// <summary>
/// TEMPORARY until Phase 15. Registered outside Development, where no real license adapter exists yet and the
/// <see cref="DevelopmentLicenseState"/> stub is forbidden ("the Release composition refuses to start with the dev stub",
/// ARCHITECTURE §9.3). As an options validator of <see cref="LicenseOptions"/> (validated on start) it makes host start
/// fail with an <see cref="OptionsValidationException"/> naming <c>Licensing</c>, which the Desktop shows as a
/// configuration error. It is also the <see cref="ILicenseState"/> registration so the container still builds, and it
/// throws if anything reads it.
/// </summary>
public sealed class MissingLicenseAdapterGuard : IValidateOptions<LicenseOptions>, ILicenseState
{
    public const string FailureMessage =
        "The license adapter is not available in this build. The development license stub is allowed only in the Development environment.";

    public LicenseSnapshot Current => throw new InvalidOperationException(FailureMessage);

    public event EventHandler<LicenseSnapshot>? Changed
    {
        add { }
        remove { }
    }

    public ValidateOptionsResult Validate(string? name, LicenseOptions options)
        => ValidateOptionsResult.Fail(OptionsFailure.For(LicenseOptions.SectionName, FailureMessage));
}
