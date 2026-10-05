using System.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace YourPOS.IntegrationTests.Fixtures;

/// <summary>
/// Deterministic lock observation for concurrency tests (review B1/B9): instead of "still not finished after N ms",
/// the server is asked who is waiting on a lock (<c>pg_stat_activity.wait_event_type = 'Lock'</c>,
/// <c>pg_blocking_pids</c>). Polls every 10 ms; <see cref="FailureTimeout"/> only bounds a broken test, it is never the
/// thing being measured. Observed through a superuser connection, which sees every session's wait state.
/// </summary>
public static class LockWaits
{
    public static readonly TimeSpan FailureTimeout = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// Waits until at least <paramref name="count"/> sessions on this database are waiting for a lock (row, transaction
    /// or advisory). Fails if one of <paramref name="mustStillWait"/> completes first: it was supposed to be blocked.
    /// </summary>
    public static async Task WaitForLockWaitersAsync(this TestDatabase db, int count, params Task[] mustStillWait)
    {
        await using var observer = await db.OpenSuperuserAsync();
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var waiting = await observer.ScalarAsync<long>("""
                SELECT count(*) FROM pg_stat_activity
                WHERE datname = @name AND wait_event_type = 'Lock' AND pid <> pg_backend_pid()
                """, new { name = db.Name });
            if (waiting >= count)
            {
                break;
            }

            await FailIfCompletedAsync(mustStillWait);
            if (watch.Elapsed > FailureTimeout)
            {
                throw new ShouldAssertException($"Expected {count} session(s) waiting for a lock; saw {waiting} after {FailureTimeout}.");
            }

            await Task.Delay(PollInterval, TestContext.Current.CancellationToken);
        }

        await FailIfCompletedAsync(mustStillWait);
    }

    /// <summary>Waits until backend <paramref name="pid"/> is blocked by another session (<c>pg_blocking_pids</c>).</summary>
    public static async Task WaitUntilBlockedAsync(this TestDatabase db, int pid, Task mustStillWait)
    {
        await using var observer = await db.OpenSuperuserAsync();
        var watch = Stopwatch.StartNew();
        while (!await observer.ScalarAsync<bool>("SELECT cardinality(pg_blocking_pids(@pid)) > 0", new { pid }))
        {
            await FailIfCompletedAsync([mustStillWait]);
            if (watch.Elapsed > FailureTimeout)
            {
                throw new ShouldAssertException($"Backend {pid} was not blocked within {FailureTimeout}.");
            }

            await Task.Delay(PollInterval, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The backend pid of the scope's connection (open inside the command transaction, so it stays the same).</summary>
    public static async Task<int> BackendPidAsync(this PosScope scope)
        => await scope.Context.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"")
            .SingleAsync(TestContext.Current.CancellationToken);

    private static async Task FailIfCompletedAsync(IEnumerable<Task> tasks)
    {
        foreach (var task in tasks)
        {
            if (task.IsCompleted)
            {
                await task; // Surfaces the task's own exception, if any.
                throw new ShouldAssertException("The operation completed although it should still be waiting for a lock.");
            }
        }
    }
}
