using System.Data;
using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Infrastructure.Persistence.Audit;

namespace YourPOS.Infrastructure.Persistence.Identity;

/// <summary>
/// <see cref="ISecurityCounterWriter"/> (R4, SECURITY.md §5.4–§5.5): writes the absolute counter values computed by the
/// handler and the failure audit row(s) in their own committed transaction on a fresh context (own connection), so the
/// counters survive whatever the command's own unit of work does. Never touches the scoped context.
/// </summary>
public sealed class SecurityCounterWriter(IDbContextFactory<PosDbContext> contexts, AuditRecordFactory records) : ISecurityCounterWriter
{
    private readonly IDbContextFactory<PosDbContext> _contexts = contexts ?? throw new ArgumentNullException(nameof(contexts));
    private readonly AuditRecordFactory _records = records ?? throw new ArgumentNullException(nameof(records));

    public async Task WriteAsync(SecurityCounterWrite write, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(write.FailureAudit);
        ArgumentNullException.ThrowIfNull(write.AdditionalAudit);
        if (write.CounterKind is not (SecurityCounterKinds.FailedLogin or SecurityCounterKinds.FailedRecovery))
        {
            throw new ArgumentException($"Unknown security counter kind '{write.CounterKind}'.", nameof(write));
        }

        if (write.CounterKind == SecurityCounterKinds.FailedLogin && write.Values is not null && write.SubjectId is null)
        {
            throw new ArgumentException("A failed-login counter change needs the subject user id.", nameof(write));
        }

        // Rows are built first: an invalid audit entry fails before anything is written.
        var audit = new List<Records.AuditLogRecord>(1 + write.AdditionalAudit.Count) { _records.Create(write.FailureAudit) };
        audit.AddRange(write.AdditionalAudit.Select(_records.Create));

        var context = _contexts.CreateDbContext();
        await using (context.ConfigureAwait(false))
        {
            var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                if (write.Values is { } values)
                {
                    var updated = await UpdateCountersAsync(context, write.CounterKind, write.SubjectId, values, ct).ConfigureAwait(false);
                    if (updated != 1)
                    {
                        throw new InvalidOperationException(
                            $"The {write.CounterKind} counter row was not found ({updated} rows updated); nothing was written.");
                    }
                }

                context.AuditLogs.AddRange(audit);
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private static Task<int> UpdateCountersAsync(
        PosDbContext context, string kind, Guid? subjectId, SecurityCounterValues values, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(values.FailedCount, nameof(values));
        var lockedUntil = values.LockedUntil?.ToUniversalTime();
        var lastFailedAt = values.LastFailedAt.ToUniversalTime();

        return kind == SecurityCounterKinds.FailedLogin
            ? context.Database.ExecuteSqlAsync($"""
                UPDATE pos.users
                SET failed_login_count = {values.FailedCount}, locked_until = {lockedUntil},
                    last_failed_login_at = {lastFailedAt}, updated_at = {lastFailedAt}
                WHERE id = {subjectId!.Value}
                """, ct)
            : context.Database.ExecuteSqlAsync($"""
                UPDATE pos.owner_recovery
                SET failed_attempt_count = {values.FailedCount}, locked_until = {lockedUntil}
                WHERE id
                """, ct);
    }
}
