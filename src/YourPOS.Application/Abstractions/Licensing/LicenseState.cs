namespace YourPOS.Application.Abstractions.Licensing;

/// <summary>License modes (LICENSING.md §5). Restricted and Invalid share the allow-list (§6.2).</summary>
public enum LicenseMode
{
    Full,
    Warning,
    Grace,
    Restricted,
    Invalid,
}

/// <summary>Why the license is in its mode (LICENSING.md §5.3). <see cref="None"/> for Full/Warning/Grace.</summary>
public enum LicenseReason
{
    None,
    NoLicense,
    Malformed,
    BadSignature,
    UnknownOrRevokedKey,
    UnsupportedFormat,
    UnsupportedEdition,
    DeviceMismatch,
    NotYetValid,
    Expired,
    ClockRollback,
    StateTampered,
}

/// <summary>Immutable result of a license evaluation (LICENSING.md §10.1).</summary>
public sealed record LicenseSnapshot(
    LicenseMode Mode,
    LicenseReason Reason,
    string? LicenseId,
    string? CustomerName,
    string? Business,
    string? Edition,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? GraceEndsAt,
    int? DaysRemaining,
    string? DeviceId,
    bool DeviceDrift,
    bool ForwardJumpPending,
    DateTimeOffset EvaluatedAt)
{
    public bool IsRestricted => Mode is LicenseMode.Restricted or LicenseMode.Invalid;
}

/// <summary>
/// Current license state port. Phase 1 serves it with DevelopmentLicenseState (Development environment only);
/// Phase 15 replaces it with LicenseStateAdapter over YourPOS.Licensing (D4).
/// </summary>
public interface ILicenseState
{
    LicenseSnapshot Current { get; }

    event EventHandler<LicenseSnapshot>? Changed;
}
