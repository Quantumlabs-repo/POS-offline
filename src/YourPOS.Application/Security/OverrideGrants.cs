using System.Diagnostics.CodeAnalysis;
using YourPOS.Application.Abstractions;

namespace YourPOS.Application.Security;

/// <summary>Whether a grant is a manager override (approver ≠ requester) or a step-up re-authentication (approver = requester).</summary>
public enum OverrideGrantKind
{
    Override,
    StepUp,
}

/// <summary>
/// A one-time, in-memory approval (SECURITY.md §6.5) issued by <c>RequestOverrideCommand</c>: a manager override
/// (approver ≠ requester) or a step-up re-authentication (approver = requester). Never persisted, single use,
/// short-lived (<see cref="Lifetime"/>), and bound to one command instance: the grant id, the permission, the
/// requester and the target request type name (<see cref="RequestName"/>) must all match when it is consumed.
/// </summary>
public sealed record OverrideGrant(
    Guid GrantId,
    OverrideGrantKind Kind,
    string Permission,
    string RequestName,
    Guid RequesterUserId,
    Guid ApproverUserId,
    DateTimeOffset ExpiresAt)
{
    /// <summary>A grant expires 60 seconds after it is issued (SECURITY.md §6.5 step 3).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
}

/// <summary>
/// Where <c>RequestOverrideCommand</c> places grants and where <c>AuthorizationBehavior</c> consumes them. A grant is
/// found only by its id and only when the permission, requester and request name match; it is removed when consumed
/// or expired, and every grant is dropped when the user session ends (<see cref="Clear"/>).
/// </summary>
public interface IOverrideGrantStore
{
    void Add(OverrideGrant grant);

    /// <summary>
    /// True when an unexpired grant <paramref name="grantId"/> exists for <paramref name="permission"/>,
    /// <paramref name="requesterUserId"/> and <paramref name="requestName"/>; it is NOT consumed.
    /// </summary>
    bool TryPeek(Guid grantId, string permission, Guid requesterUserId, string requestName, [NotNullWhen(true)] out OverrideGrant? grant);

    /// <summary>Removes and returns the grant when <see cref="TryPeek"/> would return it (atomically).</summary>
    bool TryConsume(Guid grantId, string permission, Guid requesterUserId, string requestName, [NotNullWhen(true)] out OverrideGrant? grant);

    /// <summary>Drops every grant (logout, switch user, session end).</summary>
    void Clear();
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

    public bool TryPeek(Guid grantId, string permission, Guid requesterUserId, string requestName, [NotNullWhen(true)] out OverrideGrant? grant)
        => Find(grantId, permission, requesterUserId, requestName, consume: false, out grant);

    public bool TryConsume(Guid grantId, string permission, Guid requesterUserId, string requestName, [NotNullWhen(true)] out OverrideGrant? grant)
        => Find(grantId, permission, requesterUserId, requestName, consume: true, out grant);

    public void Clear()
    {
        lock (_gate)
        {
            _grants.Clear();
        }
    }

    private bool Find(Guid grantId, string permission, Guid requesterUserId, string requestName, bool consume, [NotNullWhen(true)] out OverrideGrant? grant)
    {
        ArgumentNullException.ThrowIfNull(permission);
        ArgumentNullException.ThrowIfNull(requestName);
        var now = _clock.UtcNow;
        lock (_gate)
        {
            _grants.RemoveAll(g => g.ExpiresAt <= now);
            var index = _grants.FindIndex(g =>
                g.GrantId == grantId
                && g.RequesterUserId == requesterUserId
                && string.Equals(g.Permission, permission, StringComparison.Ordinal)
                && string.Equals(g.RequestName, requestName, StringComparison.Ordinal));
            if (index < 0)
            {
                grant = null;
                return false;
            }

            grant = _grants[index];
            if (consume)
            {
                _grants.RemoveAt(index);
            }

            return true;
        }
    }
}
