namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The scoped unit of work used by TransactionBehavior (ARCHITECTURE §5, §8; Phase 2 decision 3: ARCHITECTURE's
/// <c>ITransactionScopeFactory</c> is folded into it). Infrastructure implements it over the scoped DbContext:
/// one READ COMMITTED transaction per command, no retrying execution strategy (a half-done financial command is never
/// retried automatically).
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Begins the command's READ COMMITTED transaction. Throws <see cref="InvalidOperationException"/> when a
    /// transaction is already active in this scope (commands never nest).
    /// </summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct);

    /// <summary>Flushes tracked changes, staged audit entries and staged draft deletion.</summary>
    Task SaveChangesAsync(CancellationToken ct);
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);

    /// <summary>Rolls back. Disposing an uncommitted transaction also rolls it back.</summary>
    Task RollbackAsync(CancellationToken ct);
}
