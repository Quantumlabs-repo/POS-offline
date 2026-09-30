using YourPOS.Application.Abstractions.Persistence;

namespace YourPOS.Infrastructure.Persistence.Placeholders;

/// <summary>
/// TEMPORARY Phase 1 placeholder so the container validates before persistence exists. Phase 2 replaces it with the
/// DbContext-backed unit of work. Any use fails loudly; it never pretends to commit.
/// </summary>
public sealed class NotConfiguredUnitOfWork : IUnitOfWork
{
    internal const string Message = "Persistence is not configured: IUnitOfWork arrives in Phase 2.";

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct) => throw new InvalidOperationException(Message);

    public Task SaveChangesAsync(CancellationToken ct) => throw new InvalidOperationException(Message);
}
