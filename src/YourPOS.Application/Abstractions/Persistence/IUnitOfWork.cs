namespace YourPOS.Application.Abstractions.Persistence;

/// <summary>
/// The scoped unit of work used by TransactionBehavior (ARCHITECTURE §5, §8). Phase 2 implements it over the
/// scoped DbContext; until then Infrastructure registers a placeholder that fails clearly if used.
/// </summary>
public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct);

    /// <summary>Flushes tracked changes, including staged audit entries.</summary>
    Task SaveChangesAsync(CancellationToken ct);
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);

    Task RollbackAsync(CancellationToken ct);
}
