using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Documents;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Documents;

/// <summary>Gapless document numbers (U2, DATABASE.md §6) and their reconciliation (§14 deep mode, U2-R).</summary>
public sealed class DocumentCounterTests(PostgresFixture postgres)
{
    private static readonly TimeSpan CompletionLimit = LockWaits.FailureTimeout;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Allocation_outside_a_transaction_fails_clearly()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var scope = db.CreateServices().Scope();

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => scope.Numbers.NextAsync(DocumentKind.Sale, Ct));
        exception.Message.ShouldContain("transaction");
        (await CounterAsync(db, "SALE")).ShouldBe(1);
    }

    [Fact]
    public async Task A_rolled_back_allocation_consumes_no_number()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();

        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            (await scope.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);
            (await scope.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(2);
            await transaction.RollbackAsync(Ct);
        }

        await using (var scope = services.Scope())
        {
            // Disposing an uncommitted transaction rolls back too.
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            (await scope.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);
        }

        (await CounterAsync(db, "SALE")).ShouldBe(1);
        (await AllocateAndCommitAsync(services, DocumentKind.Sale)).ShouldBe(1);
        (await CounterAsync(db, "SALE")).ShouldBe(2);
    }

    [Fact]
    public async Task Overlapping_allocations_wait_for_the_counter_row_and_get_consecutive_numbers()
    {
        // Review B1/B9: the allocations really overlap. The holder keeps its transaction open after allocating; every other
        // allocator is verified to be waiting on the counter row (not merely "slow"); then the holder commits.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        const int count = 6;

        await using var holder = services.Scope();
        await using var held = await holder.UnitOfWork.BeginTransactionAsync(Ct);
        (await holder.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);

        var waiters = Enumerable.Range(0, count - 1)
            .Select(_ => Task.Run(() => AllocateAndCommitAsync(services, DocumentKind.Sale), Ct))
            .ToArray();
        await db.WaitForLockWaitersAsync(count - 1, waiters);

        await held.CommitAsync(Ct);
        var numbers = await Task.WhenAll(waiters).WaitAsync(CompletionLimit, Ct);

        numbers.Order().ShouldBe([2L, 3, 4, 5, 6]);
        (await CounterAsync(db, "SALE")).ShouldBe(count + 1);
    }

    [Fact]
    public async Task Counters_are_independent_per_document_type()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();

        await using var holder = services.Scope();
        await using var held = await holder.UnitOfWork.BeginTransactionAsync(Ct);
        (await holder.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);

        // The SALE row lock does not block the other counters.
        (await AllocateAndCommitAsync(services, DocumentKind.Return).WaitAsync(CompletionLimit, Ct)).ShouldBe(1);
        (await AllocateAndCommitAsync(services, DocumentKind.Purchase).WaitAsync(CompletionLimit, Ct)).ShouldBe(1);
        (await AllocateAndCommitAsync(services, DocumentKind.Purchase).WaitAsync(CompletionLimit, Ct)).ShouldBe(2);

        // ...while a second SALE allocation waits for the first one's COMMIT/ROLLBACK.
        var waiting = Task.Run(() => AllocateAndCommitAsync(services, DocumentKind.Sale), Ct);
        await db.WaitForLockWaitersAsync(1, waiting);
        await held.RollbackAsync(Ct);
        (await waiting.WaitAsync(CompletionLimit, Ct)).ShouldBe(1, "the rolled-back number is reused, never skipped");
    }

    /// <summary>
    /// Four sales started together. The open-session lock (D2 step 1) serializes them, so this proves the complete
    /// CompleteSale ordering and the reconciliation under contention; overlapping counter waits are proven by
    /// <see cref="Overlapping_allocations_wait_for_the_counter_row_and_get_consecutive_numbers"/>.
    /// </summary>
    [Fact]
    public async Task Sales_started_together_are_serialized_by_the_session_lock_numbered_consecutively_and_reconcile()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync(stock: 50m);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var sales = Enumerable.Range(0, 4).Select(index => Task.Run(async () =>
        {
            await start.Task;
            SaleLine[] lines = index % 2 == 0
                ? [new SaleLine(store.ProductA.Id, 1m), new SaleLine(store.ProductB.Id, 2m)]
                : [new SaleLine(store.ProductB.Id, 1m), new SaleLine(store.ProductA.Id, 2m)];
            return await SaleScenario.CompleteAsync(services, store.Owner.Id, lines);
        }, Ct)).ToArray();
        start.SetResult();
        var completed = await Task.WhenAll(sales).WaitAsync(CompletionLimit, Ct);

        completed.Select(sale => sale.Number).Order().ShouldBe([1L, 2, 3, 4]);
        await using var scope = services.Scope();
        var report = await scope.Integrity.RunAsync(Ct);
        report.IsClean.ShouldBeTrue();
        report.DocumentNumbers.Single(row => row.Kind == DocumentKind.Sale)
            .ShouldBe(new DocumentNumberReconciliation(DocumentKind.Sale, 5, 4, 4, 0, 0, 0, 0));
    }

    [Fact]
    public async Task Reconciliation_detects_an_unexplained_gap_and_accepts_a_retired_range()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        (await ReconcileAsync(services)).ShouldAllBe(row => row.IsConsistent);

        // A committed allocation without a document is an unexplained gap (number 2).
        await AllocateAndCommitAsync(services, DocumentKind.Sale);
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        var gap = (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale);
        gap.IsConsistent.ShouldBeFalse();
        gap.ShouldBe(new DocumentNumberReconciliation(DocumentKind.Sale, 4, 2, 3, 0, 0, 0, 0));

        // A restore records the lost range as retired (written by the owner-role restore routine): explained.
        await using var owner = await db.OpenOwnerAsync();
        await owner.ExecAsync("""
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), 'SALE', 2, 2, 'RESTORE', now())
            """);
        (await ReconcileAsync(services)).ShouldAllBe(row => row.IsConsistent);
    }

    [Fact]
    public async Task Reconciliation_detects_overlapping_ranges_and_documents_inside_a_retired_range()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await using var owner = await db.OpenOwnerAsync();

        // Retiring the used number 1 double-explains it.
        await owner.ExecAsync("""
            UPDATE pos.document_counters SET next_number = 4 WHERE document_type = 'SALE';
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), 'SALE', 1, 3, 'RESTORE', now());
            """);
        var inside = (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale);
        inside.DocumentsInRetiredRanges.ShouldBe(1);
        inside.IsConsistent.ShouldBeFalse();

        // Two overlapping retired ranges.
        await owner.ExecAsync("""
            DELETE FROM pos.document_number_retirements;
            UPDATE pos.document_counters SET next_number = 6 WHERE document_type = 'SALE';
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), 'SALE', 2, 4, 'RESTORE', now()), (gen_random_uuid(), 'SALE', 4, 5, 'RESTORE', now());
            """);
        var overlap = (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale);
        overlap.OverlappingRetiredRanges.ShouldBe(1);
        overlap.IsConsistent.ShouldBeFalse();

        // A counter behind the highest used number.
        await owner.ExecAsync("""
            DELETE FROM pos.document_number_retirements;
            UPDATE pos.document_counters SET next_number = 1 WHERE document_type = 'SALE';
            """);
        (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale).IsConsistent.ShouldBeFalse();
    }

    private static async Task<long> AllocateAndCommitAsync(IServiceProvider services, DocumentKind kind)
    {
        await using var scope = services.Scope();
        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        var number = await scope.Numbers.NextAsync(kind, Ct);
        await transaction.CommitAsync(Ct);
        return number;
    }

    private static async Task<IReadOnlyList<DocumentNumberReconciliation>> ReconcileAsync(IServiceProvider services)
    {
        await using var scope = services.Scope();
        return await scope.Integrity.ReconcileDocumentNumbersAsync(Ct);
    }

    private static async Task<long> CounterAsync(TestDatabase db, string type)
    {
        await using var app = await db.OpenAppAsync();
        return await app.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = @type", new { type });
    }
}
