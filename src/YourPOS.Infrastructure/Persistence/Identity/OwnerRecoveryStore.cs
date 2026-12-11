using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Identity;

/// <summary>
/// <see cref="IOwnerRecoveryStore"/> over the single <c>owner_recovery</c> row (SECURITY.md §5.5, DATABASE.md §3.8).
/// The hash is never logged. The global failure counter is written only by <see cref="SecurityCounterWriter"/>.
/// </summary>
public sealed class OwnerRecoveryStore(PosDbContext context) : IOwnerRecoveryStore
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public Task<OwnerRecoveryState?> GetAsync(CancellationToken ct)
        => _context.OwnerRecovery.AsNoTracking()
            .Select(row => new OwnerRecoveryState(row.CodeHash, row.FailedAttemptCount, row.LockedUntil, row.CreatedAt))
            .FirstOrDefaultAsync(ct);

    public async Task SetCodeAsync(string codeHash, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        var createdAt = now.ToUniversalTime();

        // Tracked: an existing row is overwritten in place; otherwise the single row is inserted.
        var row = await _context.OwnerRecovery.FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (row is null)
        {
            row = new OwnerRecoveryRecord();
            _context.OwnerRecovery.Add(row);
        }

        row.CodeHash = codeHash;
        row.FailedAttemptCount = 0;
        row.LockedUntil = null;
        row.CreatedAt = createdAt;
    }
}
