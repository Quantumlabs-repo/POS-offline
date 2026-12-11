namespace YourPOS.Application.Abstractions.Identity;

/// <summary>One row of the user list (no password hash, ever).</summary>
public sealed record UserSummary(
    Guid Id,
    string Username,
    string DisplayName,
    Guid RoleId,
    bool IsActive,
    string? PreferredLanguage,
    bool MustChangePassword,
    int FailedLoginCount,
    DateTimeOffset? LockedUntil,
    DateTimeOffset? LastFailedLoginAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A role with its permission codes (sorted ordinal).</summary>
public sealed record RoleSummary(Guid Id, string Name, bool IsSystem, IReadOnlyList<string> Permissions);

/// <summary>
/// Read side of Identity (ARCHITECTURE §5 "Read side"): AsNoTracking projections returning DTOs, never entities and
/// never password or recovery-code hashes. Implemented in Infrastructure.
/// </summary>
public interface IIdentityQueries
{
    /// <summary>All users ordered by username (case-insensitive); inactive users only when <paramref name="includeInactive"/>.</summary>
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(bool includeInactive, CancellationToken ct);

    Task<UserSummary?> GetUserAsync(Guid userId, CancellationToken ct);

    /// <summary>The roles ordered Owner, Manager, Cashier (system roles first, then by name).</summary>
    Task<IReadOnlyList<RoleSummary>> ListRolesAsync(CancellationToken ct);
}
