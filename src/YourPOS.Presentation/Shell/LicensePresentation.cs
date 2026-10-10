using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>The license chip of the top bar and Register header (DESIGN-SYSTEM §8.4 table).</summary>
public sealed record LicenseChip(LocalizedText Text, BadgeTone Tone);

/// <summary>Pure mapping from a license snapshot to what the shell shows (chip text, grace/expiry days).</summary>
public static class LicensePresentation
{
    /// <summary>The chip for the mode, or <see langword="null"/> for Full (no chip).</summary>
    public static LicenseChip? ChipFor(LicenseSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Mode switch
        {
            LicenseMode.Warning => new LicenseChip(LocalizedText.Plural("License.Chip.Warning", DaysUntilExpiry(snapshot, now)), BadgeTone.Warning),
            LicenseMode.Grace => new LicenseChip(LocalizedText.Plural("License.Chip.Grace", DaysLeftInGrace(snapshot, now)), BadgeTone.Warning),
            LicenseMode.Restricted => new LicenseChip(LocalizedText.Of("License.Chip.Restricted"), BadgeTone.Danger),
            LicenseMode.Invalid => new LicenseChip(LocalizedText.Of("License.Chip.Invalid"), BadgeTone.Danger),
            _ => null,
        };
    }

    /// <summary>Whole days until expiry (rounded up, never negative); prefers the evaluator's <c>DaysRemaining</c>.</summary>
    public static int DaysUntilExpiry(LicenseSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.DaysRemaining is { } days)
        {
            return Math.Max(0, days);
        }

        return snapshot.ExpiresAt is { } expires ? WholeDaysUntil(expires, now) : 0;
    }

    /// <summary>Whole days of full function left in the grace period (rounded up, never negative).</summary>
    public static int DaysLeftInGrace(LicenseSnapshot snapshot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.GraceEndsAt is { } graceEnds ? WholeDaysUntil(graceEnds, now) : 0;
    }

    private static int WholeDaysUntil(DateTimeOffset target, DateTimeOffset now)
        => Math.Max(0, (int)Math.Ceiling((target - now).TotalDays));
}
