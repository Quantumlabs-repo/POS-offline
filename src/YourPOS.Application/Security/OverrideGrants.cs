using System.Diagnostics.CodeAnalysis;
using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Security;

/// <summary>
/// A one-time, in-memory approval (SECURITY.md §6.5): a manager override (approver ≠ requester) or a step-up
/// re-authentication (approver = requester). Never persisted, single use, short-lived.
/// </summary>
public sealed record OverrideGrant(
    Guid GrantId,
    string Permission,
    Guid RequesterUserId,
    Guid ApproverUserId,
    DateTimeOffset ExpiresAt);

/// <summary>
/// Where RequestOverrideCommand (Phase 4) places grants and where AuthorizationBehavior consumes them.
/// Grants are keyed by permission and requester and are removed when consumed or expired.
/// </summary>
public interface IOverrideGrantStore
{
    void Add(OverrideGrant grant);

    /// <summary>Removes and returns an unexpired grant for <paramref name="permission"/> issued to <paramref name="requesterUserId"/>.</summary>
    bool TryConsume(string permission, Guid requesterUserId, [NotNullWhen(true)] out OverrideGrant? grant);

    /// <summary>
    /// Removes and returns an unexpired STEP-UP grant (approver == requester) for <paramref name="permission"/>; manager
    /// override grants of the same permission are left untouched ([RequiresStepUp], Phase 5).
    /// </summary>
    bool TryConsumeStepUp(string permission, Guid requesterUserId, [NotNullWhen(true)] out OverrideGrant? grant);
}

internal sealed class InMemoryOverrideGrantStore(IClock clock) : IOverrideGrantStore
{
    private readonly IClock _clock = clock;
    private readonly Lock _gate = new();
    private readonly List<OverrideGrant> _grants = [];

    public void Add(OverrideGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);
        lock (_gate)
        {
            _grants.Add(grant);
        }
    }

    public bool TryConsume(string permission, Guid requesterUserId, [NotNullWhen(true)] out OverrideGrant? grant)
        => TryConsume(permission, requesterUserId, stepUpOnly: false, out grant);

    public bool TryConsumeStepUp(string permission, Guid requesterUserId, [NotNullWhen(true)] out OverrideGrant? grant)
        => TryConsume(permission, requesterUserId, stepUpOnly: true, out grant);

    private bool TryConsume(string permission, Guid requesterUserId, bool stepUpOnly, [NotNullWhen(true)] out OverrideGrant? grant)
    {
        var now = _clock.UtcNow;
        lock (_gate)
        {
            _grants.RemoveAll(g => g.ExpiresAt <= now);
            var index = _grants.FindIndex(g =>
                g.RequesterUserId == requesterUserId
                && (!stepUpOnly || g.ApproverUserId == requesterUserId)
                && string.Equals(g.Permission, permission, StringComparison.Ordinal));
            if (index < 0)
            {
                grant = null;
                return false;
            }

            grant = _grants[index];
            _grants.RemoveAt(index);
            return true;
        }
    }
}
