using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The <c>users</c> aggregate (ARCHITECTURE §3.8, §5). Loaded users are tracked by the scoped context; changes are
/// persisted by the command's <see cref="IUnitOfWork.SaveChangesAsync"/>. Users are never deleted.
/// </summary>
public interface IUserRepository
{
    /// <summary>The user with <paramref name="id"/>, tracked, or null.</summary>
    Task<User?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// The user whose username equals <paramref name="username"/> case-insensitively (<c>lower(username)</c>, the
    /// <c>ux_users_username_ci</c> index), tracked, or null.
    /// </summary>
    Task<User?> FindByUsernameAsync(Username username, CancellationToken ct);

    /// <summary>True when at least one user exists (first-run setup is complete).</summary>
    Task<bool> AnyAsync(CancellationToken ct);

    /// <summary>True when another user (not <paramref name="excludingUserId"/>) already has this username, case-insensitively.</summary>
    Task<bool> UsernameExistsAsync(Username username, Guid? excludingUserId, CancellationToken ct);

    /// <summary>
    /// The number of active users holding the Owner role, not counting <paramref name="excludingUserId"/> — the
    /// application-side last-active-Owner check (D10; <c>trg_users_owner_invariant</c> is the backstop).
    /// </summary>
    Task<int> CountActiveOwnersAsync(Guid? excludingUserId, CancellationToken ct);

    void Add(User user);
}

/// <summary>The <c>roles</c> aggregate with its <c>role_permissions</c> (ARCHITECTURE §3.8). V1 has the three system roles.</summary>
public interface IRoleRepository
{
    /// <summary>The role with its permission links, tracked, or null.</summary>
    Task<Role?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// The permission codes granted to <paramref name="roleId"/> as stored in <c>role_permissions</c> (no tracking).
    /// An unknown role yields an empty set.
    /// </summary>
    Task<IReadOnlySet<string>> GetPermissionCodesAsync(Guid roleId, CancellationToken ct);
}

/// <summary>The single <c>owner_recovery</c> row (SECURITY.md §5.5, DATABASE.md §3.8). The hash is never logged or audited.</summary>
public sealed record OwnerRecoveryState(string CodeHash, int FailedAttemptCount, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);

/// <summary>Storage of the Owner recovery-code hash and its global failure counter.</summary>
public interface IOwnerRecoveryStore
{
    /// <summary>The current row, or null before first-run setup.</summary>
    Task<OwnerRecoveryState?> GetAsync(CancellationToken ct);

    /// <summary>
    /// Stages the single row with a new code hash created at <paramref name="now"/> and the failure counter and lockout
    /// reset (insert when absent, overwrite otherwise). Persisted by the command's SaveChanges.
    /// </summary>
    Task SetCodeAsync(string codeHash, DateTimeOffset now, CancellationToken ct);
}

/// <summary>
/// The first-run setup advisory lock (DATABASE.md §10, SECURITY.md §5.6, T15): <c>pg_advisory_xact_lock</c> on the
/// reserved setup key, held until the command transaction ends. Taken by <c>CreateInitialOwnerCommand</c> and (Phase 15)
/// <c>InstallInitialLicenseCommand</c> before they check that no user exists. Requires the command's transaction.
/// </summary>
public interface IFirstRunSetupLock
{
    Task AcquireAsync(CancellationToken ct);
}
