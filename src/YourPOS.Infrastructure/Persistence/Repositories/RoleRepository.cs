using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Identity;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary><see cref="IRoleRepository"/> over the scoped <see cref="PosDbContext"/> (ARCHITECTURE §3.8).</summary>
public sealed class RoleRepository(PosDbContext context) : IRoleRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public Task<Role?> GetAsync(Guid id, CancellationToken ct)
        => _context.Roles.Include(role => role.Permissions).FirstOrDefaultAsync(role => role.Id == id, ct);

    public async Task<IReadOnlySet<string>> GetPermissionCodesAsync(Guid roleId, CancellationToken ct)
    {
        var codes = await _context.RolePermissions.AsNoTracking()
            .Where(link => link.RoleId == roleId)
            .Select(link => link.PermissionCode)
            .ToListAsync(ct).ConfigureAwait(false);
        return codes.ToHashSet(StringComparer.Ordinal);
    }
}
