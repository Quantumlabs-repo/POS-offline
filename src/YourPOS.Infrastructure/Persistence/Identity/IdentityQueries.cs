using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Application.Identity.Policies;
using YourPOS.Domain.Identity;

namespace YourPOS.Infrastructure.Persistence.Identity;

/// <summary>
/// <see cref="IIdentityQueries"/>: AsNoTracking projections (ARCHITECTURE §5 "Read side"). The projections name their
/// columns explicitly, so password and recovery-code hashes are never read. V1 has a handful of users and three roles,
/// so the documented ordering is applied in memory.
/// </summary>
public sealed class IdentityQueries(PosDbContext context) : IIdentityQueries
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(bool includeInactive, CancellationToken ct)
    {
        var rows = await Users()
            .Where(user => includeInactive || user.IsActive)
            .Select(Projection)
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(ToSummary)
            .OrderBy(user => user.Username, StringComparer.OrdinalIgnoreCase)
            .ThenBy(user => user.Username, StringComparer.Ordinal)
            .ThenBy(user => user.Id)];
    }

    public async Task<UserSummary?> GetUserAsync(Guid userId, CancellationToken ct)
    {
        var row = await Users().Where(user => user.Id == userId).Select(Projection).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return row is null ? null : ToSummary(row);
    }

    public async Task<IReadOnlyList<RoleSummary>> ListRolesAsync(CancellationToken ct)
    {
        var roles = await _context.Roles.AsNoTracking()
            .Select(role => new { role.Id, role.Name, role.IsSystem })
            .ToListAsync(ct).ConfigureAwait(false);
        var links = await _context.RolePermissions.AsNoTracking()
            .Select(link => new { link.RoleId, link.PermissionCode })
            .ToListAsync(ct).ConfigureAwait(false);
        var codesByRole = links.ToLookup(link => link.RoleId, link => link.PermissionCode);

        return [.. roles
            .OrderBy(role => SystemOrder(role.Id))
            .ThenBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(role => role.Id)
            .Select(role => new RoleSummary(
                role.Id,
                role.Name,
                role.IsSystem,
                [.. IdentityRules.EffectivePermissions(role.Id, codesByRole[role.Id]).Order(StringComparer.Ordinal)]))];
    }

    private IQueryable<User> Users() => _context.Users.AsNoTracking();

    /// <summary>Owner, Manager, Cashier first (SystemRoles.All order), every other role after them.</summary>
    private static int SystemOrder(Guid roleId)
    {
        for (var index = 0; index < SystemRoles.All.Count; index++)
        {
            if (SystemRoles.All[index] == roleId)
            {
                return index;
            }
        }

        return SystemRoles.All.Count;
    }

    private static readonly System.Linq.Expressions.Expression<Func<User, UserRow>> Projection = user => new UserRow(
        user.Id,
        user.Username,
        user.DisplayName,
        user.RoleId,
        user.IsActive,
        user.PreferredLanguage,
        user.MustChangePassword,
        user.FailedLoginCount,
        user.LockedUntil,
        user.LastFailedLoginAt,
        user.CreatedAt,
        user.UpdatedAt);

    private static UserSummary ToSummary(UserRow row) => new(
        row.Id,
        row.Username.Value,
        row.DisplayName,
        row.RoleId,
        row.IsActive,
        row.PreferredLanguage,
        row.MustChangePassword,
        row.FailedLoginCount,
        row.LockedUntil,
        row.LastFailedLoginAt,
        row.CreatedAt,
        row.UpdatedAt);

    /// <summary>The selected columns; deliberately without <c>password_hash</c>.</summary>
    private sealed record UserRow(
        Guid Id,
        Domain.Common.Username Username,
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
}
