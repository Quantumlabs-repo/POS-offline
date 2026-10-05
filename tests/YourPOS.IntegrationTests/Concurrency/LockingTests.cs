using Npgsql;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Infrastructure.Errors;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Concurrency;

/// <summary>
/// The D2 lock order (DATABASE.md §9): (1) open cash session FOR UPDATE, (2) advisory sale lock, (3) inventory rows FOR
/// UPDATE ascending by product_id, (4) the document counter last. Deterministic: "blocked" means the server reports the
/// session waiting for a lock (<see cref="LockWaits"/>), never "not finished after N ms".
/// </summary>
public sealed class LockingTests(PostgresFixture postgres)
{
    private static readonly TimeSpan CompletionLimit = LockWaits.FailureTimeout;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inventory_locks_are_taken_in_product_id_order_and_serialize()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var a = await services.AddProductAsync("A");
        var b = await services.AddProductAsync("B");
        Guid[] ascending = [.. new[] { a.Id, b.Id }.Order()];

        await using var first = services.Scope();
        await using var t1 = await first.UnitOfWork.BeginTransactionAsync(Ct);
        var locked = await first.Inventory.GetForUpdateAsync([ascending[1], ascending[0]], Ct);
        locked.Select(item => item.ProductId).ShouldBe(ascending, "rows come back (and are locked) in product_id order");

        var second = Task.Run(async () =>
        {
            await using var scope = services.Scope();
            await using var t2 = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var items = await scope.Inventory.GetForUpdateAsync([ascending[0], ascending[1]], Ct);
            await t2.CommitAsync(Ct);
            return items.Count;
        }, Ct);

        await db.WaitForLockWaitersAsync(1, second); // the second command waits for the first one's row locks
        await t1.CommitAsync(Ct);
        (await second.WaitAsync(CompletionLimit, Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task Rows_are_locked_in_ascending_product_id_order_whatever_the_requested_order()
    {
        // Review B1: proves the ORDER BY itself, with no other lock serializing the commands first. The holder locks the
        // lower id; the waiter asks for [higher, lower]. Locking in ascending order, the waiter must block on the lower id
        // BEFORE touching the higher one, so a probe can still take the higher row with NOWAIT. Had the waiter locked in
        // request order, it would already hold the higher row (the classic deadlock half) and the probe would fail.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var a = await services.AddProductAsync("A");
        var b = await services.AddProductAsync("B");
        Guid[] ascending = [.. new[] { a.Id, b.Id }.Order()];

        // Without ORDER BY, `product_id = ANY(...) FOR UPDATE` locks in physical (heap/ctid) order, and UUIDv7 rows inserted
        // in id order already sit in id order. Move the lower id's row physically after the higher one (DELETE + INSERT in
        // one statement: a new tuple, not a HOT update, and the dead tuple cannot be pruned and reused meanwhile), so only
        // the ORDER BY can produce ascending lock order.
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""
                WITH moved AS (DELETE FROM pos.inventory_items WHERE product_id = @id RETURNING *)
                INSERT INTO pos.inventory_items SELECT * FROM moved
                """, new { id = ascending[0] });
            (await owner.ListAsync<Guid>("SELECT product_id FROM pos.inventory_items ORDER BY ctid"))
                .ShouldBe([ascending[1], ascending[0]], "heap order is now the reverse of id order");
        }

        await using var holder = services.Scope();
        await using var held = await holder.UnitOfWork.BeginTransactionAsync(Ct);
        (await holder.Inventory.GetForUpdateAsync([ascending[0]], Ct)).ShouldHaveSingleItem();

        var waiterPid = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = Task.Run(async () =>
        {
            await using var scope = services.Scope();
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            waiterPid.SetResult(await scope.BackendPidAsync());
            var items = await scope.Inventory.GetForUpdateAsync([ascending[1], ascending[0]], Ct);
            await transaction.CommitAsync(Ct);
            return items.Select(item => item.ProductId).ToArray();
        }, Ct);
        var pid = await waiterPid.Task.WaitAsync(CompletionLimit, Ct);
        await db.WaitUntilBlockedAsync(pid, waiter);

        await using (var probe = await db.OpenAppAsync())
        {
            await using var probeTransaction = await probe.BeginTransactionAsync(Ct);
            (await probe.ScalarAsync<int>("SELECT 1 FROM pos.inventory_items WHERE product_id = @id FOR UPDATE NOWAIT", new { id = ascending[1] }))
                .ShouldBe(1, "the waiter has not locked the higher product_id yet");

            // ...while the lower one is held: NOWAIT is refused with 55P03, which the app reports as a lock-timeout conflict.
            var refused = await probe.ShouldFailAsync(
                "SELECT 1 FROM pos.inventory_items WHERE product_id = @id FOR UPDATE NOWAIT", PostgresErrorCodes.LockNotAvailable, args: new { id = ascending[0] });
            Sql.Translate(refused).Code.ShouldBe(PersistenceConflictCodes.LockTimeout);
            await probeTransaction.RollbackAsync(Ct);
        }

        await held.CommitAsync(Ct);
        (await waiter.WaitAsync(CompletionLimit, Ct)).ShouldBe(ascending);
    }

    /// <summary>
    /// End-to-end D2 order with lines in opposite orders. The session lock (step 1) serializes the two sales before they
    /// reach the inventory rows, so this proves the whole unit of work under contention, not the row order itself (that is
    /// <see cref="Rows_are_locked_in_ascending_product_id_order_whatever_the_requested_order"/>).
    /// </summary>
    [Fact]
    public async Task Concurrent_sales_with_reversed_line_order_complete_and_reconcile()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 100m);

        for (var round = 0; round < 5; round++)
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var hooks = new SaleHooks { AfterSessionLock = () => gate.Task };
            var forward = Task.Run(() => SaleScenario.CompleteAsync(services, store.Owner.Id,
                [new SaleLine(store.ProductA.Id, 1m), new SaleLine(store.ProductB.Id, 1m)], hooks: hooks), Ct);
            var reverse = Task.Run(() => SaleScenario.CompleteAsync(services, store.Owner.Id,
                [new SaleLine(store.ProductB.Id, 1m), new SaleLine(store.ProductA.Id, 1m)], hooks: hooks), Ct);
            await db.WaitForLockWaitersAsync(1, forward, reverse); // one holds the session lock at the gate, the other waits for it
            gate.SetResult();
            await Task.WhenAll(forward, reverse).WaitAsync(CompletionLimit, Ct);
        }

        await using var scope = services.Scope();
        (await scope.Integrity.RunAsync(Ct)).IsClean.ShouldBeTrue();
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.sales")).ShouldBe(10);
        (await app.ListAsync<decimal>("SELECT quantity_on_hand FROM pos.inventory_items ORDER BY product_id")).ShouldBe([90m, 90m]);
    }

    [Fact]
    public async Task A_posting_holding_the_session_lock_blocks_a_concurrent_close_which_then_sees_the_sale()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var sessionLocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSale = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var sale = Task.Run(() => SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 2m)], hooks: new SaleHooks
        {
            AfterSessionLock = async () =>
            {
                sessionLocked.SetResult();
                await releaseSale.Task;
            },
        }), Ct);
        await sessionLocked.Task.WaitAsync(CompletionLimit, Ct);

        var close = Task.Run(async () =>
        {
            await using var scope = services.Scope();
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var session = (await scope.CashSessions.GetOpenForUpdateAsync(Ct))!;
            var expected = await scope.CashSessions.ComputeExpectedCashAsync(session.Id, Ct);
            session.Close(expected, expected, null, store.Owner.Id, services.Now().AddMinutes(1)).IsSuccess.ShouldBeTrue();
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
            return expected;
        }, Ct);

        await db.WaitForLockWaitersAsync(1, close); // closing waits for the in-flight sale (D2 step 1)
        releaseSale.SetResult();
        await sale.WaitAsync(CompletionLimit, Ct);

        // 100 opening + the 10.00 cash sale committed before the close read the drawer.
        (await close.WaitAsync(CompletionLimit, Ct)).ShouldBe(new Money(110m));
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT status || ':' || expected_amount || ':' || difference_amount FROM pos.cash_sessions WHERE id = @id", new { id = store.Session.Id }))
            .ShouldBe("CLOSED:110.0000:0.0000");

        // A posting after the close finds no open session.
        await Should.ThrowAsync<InvalidOperationException>(() => SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]));
    }

    [Fact]
    public async Task The_advisory_sale_lock_serializes_the_same_sale_only()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var saleId = Guid.CreateVersion7();

        await using var first = services.Scope();
        await using var t1 = await first.UnitOfWork.BeginTransactionAsync(Ct);
        await first.Sales.LockForReturnAsync(saleId, Ct);

        var sameSale = Task.Run(() => LockAndCommitAsync(services, saleId), Ct);
        var otherSale = Task.Run(() => LockAndCommitAsync(services, Guid.CreateVersion7()), Ct);

        await otherSale.WaitAsync(CompletionLimit, Ct);
        await db.WaitForLockWaitersAsync(1, sameSale); // a second return on the same sale waits (D2 step 2)
        await t1.CommitAsync(Ct);
        await sameSale.WaitAsync(CompletionLimit, Ct);

        // Outside a transaction the lock is refused (a session-less advisory lock would be meaningless).
        await using var noTransaction = services.Scope();
        await Should.ThrowAsync<InvalidOperationException>(() => noTransaction.Sales.LockForReturnAsync(saleId, Ct));
    }

    [Fact]
    public async Task Locking_reads_require_the_command_transaction()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await using var scope = services.Scope();

        await Should.ThrowAsync<InvalidOperationException>(() => scope.CashSessions.GetOpenForUpdateAsync(Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => scope.Inventory.GetForUpdateAsync([Guid.CreateVersion7()], Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => scope.Numbers.NextAsync(DocumentKind.Sale, Ct));

        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        await Should.ThrowAsync<InvalidOperationException>(() => scope.UnitOfWork.BeginTransactionAsync(Ct));
    }

    [Fact]
    public async Task The_app_role_cannot_lock_insert_only_rows()
    {
        // Why the sale lock is advisory (DATABASE.md §3.6, D2): FOR UPDATE needs UPDATE privilege.
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();
        await using var transaction = await app.BeginTransactionAsync(Ct);
        (await Should.ThrowAsync<PostgresException>(() => app.ExecAsync("SELECT 1 FROM pos.sales FOR UPDATE")))
            .SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
    }

    private static async Task LockAndCommitAsync(IServiceProvider services, Guid saleId)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        await scope.Sales.LockForReturnAsync(saleId, Ct);
        await transaction.CommitAsync(Ct);
    }
}
