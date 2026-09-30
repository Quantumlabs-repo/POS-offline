using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Licensing;

namespace YourPOS.Infrastructure.Licensing;

/// <summary>
/// TEMPORARY development stub (ARCHITECTURE §9.3): always <see cref="LicenseMode.Full"/>. Registered by
/// <see cref="DependencyInjection.AddInfrastructure"/> ONLY when the host environment is Development. Phase 15 replaces
/// it with <c>LicenseStateAdapter</c>; outside Development, <see cref="MissingLicenseAdapterGuard"/> refuses to start.
/// </summary>
public sealed class DevelopmentLicenseState : ILicenseState
{
    public DevelopmentLicenseState(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Current = new LicenseSnapshot(
            Mode: LicenseMode.Full,
            Reason: LicenseReason.None,
            LicenseId: "DEVELOPMENT",
            CustomerName: "Development",
            Business: "Development",
            Edition: "Development",
            ExpiresAt: null,
            GraceEndsAt: null,
            DaysRemaining: null,
            DeviceId: null,
            DeviceDrift: false,
            ForwardJumpPending: false,
            EvaluatedAt: clock.UtcNow);
    }

    public LicenseSnapshot Current { get; }

    // The stub never changes state.
    public event EventHandler<LicenseSnapshot>? Changed
    {
        add { }
        remove { }
    }
}
