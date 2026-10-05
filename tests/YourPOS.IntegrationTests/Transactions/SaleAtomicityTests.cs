using System.Text.Json;
using Npgsql;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Documents;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Transactions;

/// <summary>
/// The CompleteSale unit of work is all-or-nothing (DATABASE.md §9, U2, U4; CLAUDE.md §13): a failure before COMMIT
/// leaves no rows, consumes no number and keeps the checkout draft.
/// </summary>
public sealed class SaleAtomicityTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_completed_sale_commits_everything_together()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var user = new TestCurrentUser();
        var services = db.CreateServices(currentUser: user);
        var store = await services.SeedStoreAsync();
        user.UserId = store.Owner.Id;
        var cartId = Guid.CreateVersion7();
        await SaveDraftAsync(services, cartId, store.Owner.Id, store.Session.Id);

        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id,
            [new SaleLine(store.ProductA.Id, 2m), new SaleLine(store.ProductB.Id, 1m)], cartId);

        sale.Id.ShouldBe(cartId);
        sale.Number.ShouldBe(1);
        var state = await StateAsync(db);
        state.ShouldBe(new DbState(Sales: 1, SaleItems: 2, Payments: 1, SaleMovements: 2, Audit: 1, Drafts: 0, NextSaleNumber: 2, StockA: 8m, StockB: 9m));

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT event_type || ':' || outcome || ':' || (user_id = @user)::text FROM pos.audit_logs", new { user = store.Owner.Id }))
            .ShouldBe("sale.completed:SUCCESS:true");
        await using var scope = services.Scope();
        (await scope.Integrity.RunAsync(Ct)).IsClean.ShouldBeTrue();
        (await SaveDraftOutcomeAsync(services, cartId, store.Owner.Id, store.Session.Id))
            .ShouldBe(DraftSaveOutcome.CartAlreadyCompleted, "stale-save guard");
        (await StateAsync(db)).Drafts.ShouldBe(0, "the late autosave wrote nothing");
    }

    [Fact]
    public async Task A_failure_before_commit_leaves_no_rows_consumes_no_number_and_keeps_the_draft()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var cartId = Guid.CreateVersion7();
        await SaveDraftAsync(services, cartId, store.Owner.Id, store.Session.Id);
        var before = await StateAsync(db);

        await Should.ThrowAsync<InjectedFailureException>(() => SaleScenario.CompleteAsync(services, store.Owner.Id,
            [new SaleLine(store.ProductA.Id, 2m)], cartId, new SaleHooks { BeforeCommit = () => throw new InjectedFailureException() }));

        var after = await StateAsync(db);
        after.ShouldBe(before);
        after.ShouldBe(new DbState(0, 0, 0, 0, 0, Drafts: 1, NextSaleNumber: 1, StockA: 10m, StockB: 10m));

        await using (var scope = services.Scope())
        {
            (await scope.Drafts.GetAsync(Ct))!.CartId.ShouldBe(cartId, "the cart is not sold, so its draft is still offered");
        }

        // The retried command gets number 1: nothing was consumed.
        var retried = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 2m)], cartId);
        retried.Number.ShouldBe(1);
        (await StateAsync(db)).Drafts.ShouldBe(0);
    }

    [Fact]
    public async Task A_database_failure_inside_SaveChanges_rolls_back_the_whole_unit()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        var before = await StateAsync(db);

        // Re-using a completed cart id: the sales PK rejects the INSERT inside SaveChanges, after the number was allocated.
        var existing = await FirstSaleIdAsync(db);
        await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(
            () => SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)], existing));

        (await StateAsync(db)).ShouldBe(before);
        await using var scope = services.Scope();
        (await scope.Integrity.RunAsync(Ct)).IsClean.ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_SaveChanges_aborts_the_command_transaction_so_nothing_after_it_can_commit()
    {
        // Review B7: EF auto-savepoints are off. With them, EF would roll back to a savepoint around the failed SaveChanges
        // and the transaction would stay usable: a handler that swallowed the error could allocate more and COMMIT, and the
        // number allocated before the failure would be consumed without a document (U2).
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await services.AddCategoryAsync("Drinks");
        var before = await StateAsync(db);

        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            scope.Context.Database.AutoSavepointsEnabled.ShouldBeFalse();
            (await scope.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);
            scope.Context.Categories.Add(Category.Create("Drinks", services.Now()));

            var failure = await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
            failure.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);

            // The whole transaction is aborted: nothing more can run in it...
            (await Should.ThrowAsync<PostgresException>(() => scope.Numbers.NextAsync(DocumentKind.Sale, Ct)))
                .SqlState.ShouldBe(PostgresErrorCodes.InFailedSqlTransaction);

            // ...and COMMIT refuses loudly: PostgreSQL would answer COMMIT of an aborted transaction with a silent ROLLBACK,
            // and a handler that swallowed the error must not report a committed command.
            (await Should.ThrowAsync<InvalidOperationException>(() => transaction.CommitAsync(Ct))).Message.ShouldContain("aborted");
            await transaction.RollbackAsync(Ct);
        }

        (await StateAsync(db)).ShouldBe(before, "no number consumed, nothing persisted");
        (await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)])).Number.ShouldBe(1);
    }

    [Fact]
    public async Task A_transaction_without_a_failed_SaveChanges_commits_normally_and_a_failure_outside_one_marks_nothing()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await services.AddCategoryAsync("Drinks");

        // A failed SaveChanges without a command transaction (autocommit) leaves the next transaction of the scope usable.
        await using var scope = services.Scope();
        scope.Context.Categories.Add(Category.Create("Drinks", services.Now()));
        await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
        scope.Context.ChangeTracker.Clear();

        await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
        (await scope.Numbers.NextAsync(DocumentKind.Sale, Ct)).ShouldBe(1);
        await transaction.CommitAsync(Ct);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'")).ShouldBe(2);
    }

    internal static async Task SaveDraftAsync(IServiceProvider services, Guid cartId, Guid ownerId, Guid? sessionId)
        => (await SaveDraftOutcomeAsync(services, cartId, ownerId, sessionId)).ShouldBe(DraftSaveOutcome.Saved);

    private static async Task<DraftSaveOutcome> SaveDraftOutcomeAsync(IServiceProvider services, Guid cartId, Guid ownerId, Guid? sessionId)
    {
        await using var scope = services.Scope();
        using var payload = JsonDocument.Parse("""{"lines":[{"productId":"x","quantity":2}]}""");
        return await scope.Drafts.UpsertAsync(
            new CheckoutDraft(CheckoutDraft.MainTerminal, cartId, ownerId, sessionId, payload.RootElement.Clone(), 1, services.Now()), Ct);
    }

    private static async Task<Guid> FirstSaleIdAsync(TestDatabase db)
    {
        await using var app = await db.OpenAppAsync();
        return await app.ScalarAsync<Guid>("SELECT id FROM pos.sales LIMIT 1");
    }

    private static async Task<DbState> StateAsync(TestDatabase db)
    {
        await using var owner = await db.OpenOwnerAsync();
        var stock = await owner.ListAsync<string, decimal>("""
            SELECT p.name, i.quantity_on_hand FROM pos.inventory_items i JOIN pos.products p ON p.id = i.product_id
            """);
        return new DbState(
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.sales"),
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.sale_items"),
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.payments"),
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.stock_movements WHERE movement_type = 'SALE'"),
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs"),
            await owner.ScalarAsync<long>("SELECT count(*) FROM pos.checkout_drafts"),
            await owner.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'"),
            stock.Single(row => row.Item1 == "Product A").Item2,
            stock.Single(row => row.Item1 == "Product B").Item2);
    }

    private sealed record DbState(long Sales, long SaleItems, long Payments, long SaleMovements, long Audit, long Drafts, long NextSaleNumber, decimal StockA, decimal StockB);

    private sealed class InjectedFailureException : Exception
    {
        public InjectedFailureException()
            : base("Injected failure before COMMIT.")
        {
        }
    }
}
