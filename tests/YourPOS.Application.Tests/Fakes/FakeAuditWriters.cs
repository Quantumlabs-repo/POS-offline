using System.Collections.Concurrent;
using YourPOS.Application.Abstractions.Audit;

namespace YourPOS.Application.Tests.Fakes;

/// <summary>Stands in for the independent (own transaction) audit writer.</summary>
public sealed class FakeIndependentAuditWriter : IIndependentAuditWriter
{
    private readonly ConcurrentQueue<AuditEntry> _entries = new();

    public IReadOnlyList<AuditEntry> Entries => [.. _entries];

    public Exception? ThrowOnWrite { get; set; }

    public Task WriteAsync(AuditEntry entry, CancellationToken ct)
    {
        if (ThrowOnWrite is { } exception)
        {
            return Task.FromException(exception);
        }

        _entries.Enqueue(entry);
        return Task.CompletedTask;
    }
}

/// <summary>Stands in for the security-counter writer, which commits in its own transaction (R4).</summary>
public sealed class FakeSecurityCounterWriter : ISecurityCounterWriter
{
    private readonly ConcurrentQueue<SecurityCounterWrite> _committed = new();

    public IReadOnlyList<SecurityCounterWrite> Committed => [.. _committed];

    public Task WriteAsync(SecurityCounterWrite write, CancellationToken ct)
    {
        _committed.Enqueue(write);
        return Task.CompletedTask;
    }
}
