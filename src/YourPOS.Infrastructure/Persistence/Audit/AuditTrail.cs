using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Audit;

namespace YourPOS.Infrastructure.Persistence.Audit;

/// <summary>
/// Stages audit rows in the scoped <see cref="PosDbContext"/>; they are inserted by the command's own SaveChanges, so the
/// audit record and the business change commit or roll back together (ARCHITECTURE §9.2, SECURITY.md §13.3).
/// </summary>
public sealed class AuditTrail(PosDbContext context, AuditRecordFactory records) : IAuditTrail
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly AuditRecordFactory _records = records ?? throw new ArgumentNullException(nameof(records));

    public void Stage(AuditEntry entry) => _context.AuditLogs.Add(_records.Create(entry));
}

/// <summary>
/// Writes one audit row in its own short transaction on a fresh context (ARCHITECTURE §9.2): used for
/// <c>permission.denied</c>, whose command transaction never starts, and for failures that must survive a rollback.
/// </summary>
public sealed class IndependentAuditWriter(IDbContextFactory<PosDbContext> contexts, AuditRecordFactory records) : IIndependentAuditWriter
{
    private readonly IDbContextFactory<PosDbContext> _contexts = contexts ?? throw new ArgumentNullException(nameof(contexts));
    private readonly AuditRecordFactory _records = records ?? throw new ArgumentNullException(nameof(records));

    public async Task WriteAsync(AuditEntry entry, CancellationToken ct)
    {
        var record = _records.Create(entry);
        var context = _contexts.CreateDbContext();
        await using (context.ConfigureAwait(false))
        {
            context.AuditLogs.Add(record);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
        }
    }
}
