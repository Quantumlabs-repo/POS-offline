using YourPOS.Application.Abstractions.Persistence;

namespace YourPOS.Application.Tests.Fakes;

/// <summary>Records begin/save/commit/rollback/dispose in order.</summary>
public sealed class FakeUnitOfWork(StepRecorder steps) : IUnitOfWork
{
    private readonly StepRecorder _steps = steps;
    private readonly Lock _gate = new();
    private readonly List<string> _events = [];

    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_gate)
            {
                return [.. _events];
            }
        }
    }

    public Exception? ThrowOnSave { get; set; }

    /// <summary>Whether the token passed to the last CommitAsync could be cancelled.</summary>
    public bool? CommitTokenCanBeCanceled { get; private set; }

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct)
    {
        _steps.Record("Transaction");
        Add("Begin");
        return Task.FromResult<IUnitOfWorkTransaction>(new Transaction(this));
    }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        Add("Save");
        return ThrowOnSave is { } exception ? Task.FromException(exception) : Task.CompletedTask;
    }

    private void Add(string item)
    {
        lock (_gate)
        {
            _events.Add(item);
        }
    }

    private sealed class Transaction(FakeUnitOfWork owner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct)
        {
            owner.CommitTokenCanBeCanceled = ct.CanBeCanceled;
            owner.Add("Commit");
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct)
        {
            owner.Add("Rollback");
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            owner.Add("Dispose");
            return ValueTask.CompletedTask;
        }
    }
}
