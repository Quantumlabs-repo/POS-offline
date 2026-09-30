using YourPOS.Application.Abstractions.Licensing;

namespace YourPOS.Application.Tests.Fakes;

public sealed class FakeLicenseState(StepRecorder steps) : ILicenseState
{
    private readonly StepRecorder _steps = steps;
    private LicenseSnapshot _current = Snapshot(LicenseMode.Full, LicenseReason.None);

    public event EventHandler<LicenseSnapshot>? Changed;

    public int Reads { get; private set; }

    public LicenseSnapshot Current
    {
        get
        {
            Reads++;
            _steps.Record("LicensePolicy");
            return _current;
        }
    }

    public void Set(LicenseMode mode, LicenseReason reason = LicenseReason.None)
    {
        _current = Snapshot(mode, reason);
        Changed?.Invoke(this, _current);
    }

    private static LicenseSnapshot Snapshot(LicenseMode mode, LicenseReason reason)
        => new(mode, reason, "LIC-TEST", "Customer", "Business", "Standard", null, null, null, null, false, false, DateTimeOffset.UnixEpoch);
}
