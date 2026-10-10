using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;

namespace YourPOS.Infrastructure.Persistence.Repositories;

/// <summary>
/// <see cref="IUserRepository"/> over the scoped <see cref="PosDbContext"/> (ARCHITECTURE §3.8, §5). Username lookups
/// compare <c>lower(username)</c> in SQL so they use <c>ux_users_username_ci</c> and agree with the database's notion of
/// uniqueness. Loaded users are tracked; <c>xmin</c> (a system column, not in <c>*</c>) is selected explicitly for the
/// concurrency token.
/// </summary>
public sealed class UserRepository(PosDbContext context) : IUserRepository
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public Task<User?> GetAsync(Guid id, CancellationToken ct)
        => _context.Users.FirstOrDefaultAsync(user => user.Id == id, ct);

    public async Task<User?> FindByUsernameAsync(Username username, CancellationToken ct)
    {
        var value = RequireValue(username);

        // ux_users_username_ci guarantees at most one row.
        var users = await _context.Users
            .FromSql($"SELECT u.*, u.xmin FROM pos.users u WHERE lower(u.username) = lower({value})")
            .ToListAsync(ct).ConfigureAwait(false);
        return users.Count switch
        {
            0 => null,
            1 => users[0],
            _ => throw new InvalidOperationException("More than one user matches the username case-insensitively; ux_users_username_ci is missing."),
        };
    }

    public Task<bool> AnyAsync(CancellationToken ct) => _context.Users.AnyAsync(ct);

    public Task<bool> UsernameExistsAsync(Username username, Guid? excludingUserId, CancellationToken ct)
    {
        var value = RequireValue(username);
        return _context.Users
            .FromSql($"SELECT u.*, u.xmin FROM pos.users u WHERE lower(u.username) = lower({value})")
            .AsNoTracking()
            .AnyAsync(user => excludingUserId == null || user.Id != excludingUserId, ct);
    }

    public Task<int> CountActiveOwnersAsync(Guid? excludingUserId, CancellationToken ct)
        => _context.Users.CountAsync(
            user => user.RoleId == SystemRoles.OwnerId && user.IsActive && (excludingUserId == null || user.Id != excludingUserId),
            ct);

    public void Add(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        _context.Users.Add(user);
    }

    private static string RequireValue(Username username)
        => username.Value ?? throw new ArgumentException("An uninitialized username cannot be looked up.", nameof(username));
}
