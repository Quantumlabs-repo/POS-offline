using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using YourPOS.Application.Abstractions.Persistence;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// <see cref="IUnitOfWork"/> over the scoped <see cref="PosDbContext"/> (ARCHITECTURE §5, Phase 2 decision 3): one
/// READ COMMITTED transaction per command, without EF auto-savepoints; no retrying execution strategy. <see cref="SaveChangesAsync"/> flushes tracked
/// changes (including staged audit rows) and then the staged checkout-draft deletion, atomically.
/// </summary>
public sealed class UnitOfWork(PosDbContext context, StagedCheckoutDraftDeletion draftDeletion) : IUnitOfWork
{
    private readonly PosDbContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly StagedCheckoutDraftDeletion _draftDeletion = draftDeletion ?? throw new ArgumentNullException(nameof(draftDeletion));
    private UnitOfWorkTransaction? _active;

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct)
    {
        if (_context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A command transaction is already active in this scope; commands never nest.");
        }

        // No automatic savepoints (EF creates one around every SaveChanges inside a user transaction and rolls back to it on
        // failure). With them, a failed SaveChanges would leave the transaction usable: a handler that caught the error
        // could carry on and COMMIT the work done before it, e.g. a consumed document number without its document (U2).
        // Without them, PostgreSQL aborts the whole transaction, every later statement fails with 25P02 and COMMIT turns
        // into a rollback: a command is all-or-nothing (DATABASE.md §9).
        _context.Database.AutoSavepointsEnabled = false;
        var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
        _active = new UnitOfWorkTransaction(transaction);
        return _active;
    }

    /// <summary>
    /// A failure inside the command transaction marks it failed (the exception still propagates unchanged): PostgreSQL has
    /// aborted it, and its COMMIT would be silently answered with ROLLBACK. <see cref="IUnitOfWorkTransaction.CommitAsync"/>
    /// then throws instead of pretending to succeed, so a handler that swallowed the error cannot report a committed
    /// command that persisted nothing.
    /// </summary>
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await SaveCoreAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            if (_active is { } active && ReferenceEquals(_context.Database.CurrentTransaction, active.Inner))
            {
                active.Failed = true;
            }

            throw;
        }
    }

    private async Task SaveCoreAsync(CancellationToken ct)
    {
        if (!_draftDeletion.IsStaged)
        {
            await _context.SaveChangesAsync(ct).ConfigureAwait(false);
            return;
        }

        // The tracked changes and the draft deletion must commit together (CompleteSale, §8.1 step 12).
        var ownTransaction = _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false)
            : null;
        try
        {
            await _context.SaveChangesAsync(ct).ConfigureAwait(false);
            await _draftDeletion.ExecuteAsync(_context, ct).ConfigureAwait(false);
            if (ownTransaction is not null)
            {
                await ownTransaction.CommitAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            if (ownTransaction is not null)
            {
                await ownTransaction.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private sealed class UnitOfWorkTransaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public IDbContextTransaction Inner { get; } = transaction;

        public bool Failed { get; set; }

        public Task CommitAsync(CancellationToken ct)
            => Failed
                ? throw new InvalidOperationException(
                    "The command transaction was aborted by a failed SaveChanges and cannot commit (PostgreSQL would roll it back). " +
                    "Roll it back or dispose it.")
                : Inner.CommitAsync(ct);

        public Task RollbackAsync(CancellationToken ct) => Inner.RollbackAsync(ct);

        public ValueTask DisposeAsync() => Inner.DisposeAsync();
    }
}

/// <summary>
/// Scoped holder of a staged <c>checkout_drafts</c> deletion (<see cref="ICheckoutDraftStore.Delete"/>). A plain
/// <c>DELETE … WHERE terminal_id = …</c> is used instead of a tracked stub entity so that deleting a draft that does not
/// exist is a no-op rather than a concurrency failure of the whole command.
/// </summary>
public sealed class StagedCheckoutDraftDeletion
{
    private string? _terminalId;

    public bool IsStaged => _terminalId is not null;

    public void Stage(string terminalId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(terminalId);
        _terminalId = terminalId;
    }

    internal async Task ExecuteAsync(PosDbContext context, CancellationToken ct)
    {
        if (_terminalId is not { } terminalId)
        {
            return;
        }

        await context.Database.ExecuteSqlAsync($"DELETE FROM pos.checkout_drafts WHERE terminal_id = {terminalId}", ct)
            .ConfigureAwait(false);
        _terminalId = null;
    }
}
