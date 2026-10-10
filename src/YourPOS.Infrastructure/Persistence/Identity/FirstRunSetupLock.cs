using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;

namespace YourPOS.Infrastructure.Persistence.Identity;

/// <summary>
/// <see cref="IFirstRunSetupLock"/> (DATABASE.md §10, SECURITY.md §5.6, T15): a transaction-level advisory lock on the
/// reserved <see cref="LockKey"/>, released by COMMIT/ROLLBACK of the command transaction.
/// </summary>
public sealed class FirstRunSetupLock(PosDbContext context) : IFirstRunSetupLock
{
    /// <summary>
    /// Reserved advisory-lock key text, hashed with <c>hashtextextended(key, 0)</c>. Shared by
    /// <c>CreateInitialOwnerCommand</c> and (Phase 15) <c>InstallInitialLicenseCommand</c>; no other code may use it
    /// (the other reserved keys are <c>users:owner_invariant</c> in routines.sql and <c>sale:&lt;id&gt;</c> for returns).
    /// </summary>
    public const string LockKey = "setup:first_run";

    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public async Task AcquireAsync(CancellationToken ct)
    {
        _context.Database.RequireTransaction(nameof(IFirstRunSetupLock) + "." + nameof(AcquireAsync));
        await _context.Database
            .ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({LockKey}, 0))", ct)
            .ConfigureAwait(false);
    }
}
