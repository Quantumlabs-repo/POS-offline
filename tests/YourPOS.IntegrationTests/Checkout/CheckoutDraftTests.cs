using System.Text.Json;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Identity;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Checkout;

/// <summary>
/// The crash-recovery checkout draft (U4, U13; DATABASE.md §3.4, ARCHITECTURE §11.4): one upserted row
/// <c>'main'</c>, owned by the cashier who created it, with no number and no stock, cash or financial effect; deleted
/// inside the sale transaction (see also <see cref="Transactions.SaleAtomicityTests"/>).
/// </summary>
public sealed class CheckoutDraftTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upsert_keeps_a_single_main_row_owned_by_the_cashier_and_has_no_business_effect()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var cashier = await services.AddUserAsync("cashier1", SystemRoles.CashierId);
        var before = await BusinessStateAsync(db);

        var firstCart = Guid.CreateVersion7();
        (await SaveAsync(services, firstCart, cashier.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":1}]}""")).ShouldBe(DraftSaveOutcome.Saved);
        var secondCart = Guid.CreateVersion7();
        (await SaveAsync(services, secondCart, cashier.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":3}]}""", version: 2))
            .ShouldBe(DraftSaveOutcome.Saved, "same owner, same timestamp: accepted");

        await using var owner = await db.OpenOwnerAsync();
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pos.checkout_drafts")).ShouldBe(1);
        (await owner.ScalarAsync<string>("""
            SELECT terminal_id || '|' || cart_id || '|' || user_id || '|' || payload_version || '|' || (payload #>> '{lines,0,quantity}')
            FROM pos.checkout_drafts
            """)).ShouldBe($"main|{secondCart}|{cashier.Id}|2|3");

        await using (var scope = services.Scope())
        {
            var draft = (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull();
            draft.TerminalId.ShouldBe(CheckoutDraft.MainTerminal);
            draft.CartId.ShouldBe(secondCart);
            draft.OwnerUserId.ShouldBe(cashier.Id);
            draft.CashSessionId.ShouldBe(store.Session.Id);
            draft.PayloadVersion.ShouldBe(2);
            draft.UpdatedAt.ShouldBe(services.Now());
        }

        // A draft is not a sale: no number column, no counter movement, no stock, cash, sale or audit rows.
        (await owner.ListAsync<string>("""
            SELECT column_name::text FROM information_schema.columns
            WHERE table_schema = 'pos' AND table_name = 'checkout_drafts' ORDER BY column_name
            """)).ShouldBe(["cart_id", "cash_session_id", "payload", "payload_version", "terminal_id", "updated_at", "user_id"]);
        (await BusinessStateAsync(db)).ShouldBe(before);
    }

    [Fact]
    public async Task A_save_by_another_user_never_takes_over_the_draft()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var first = await services.AddUserAsync("cashier1", SystemRoles.CashierId);
        var second = await services.AddUserAsync("cashier2", SystemRoles.CashierId);
        var cart = Guid.CreateVersion7();
        (await SaveAsync(services, cart, first.Id, store.Session.Id, """{"lines":[]}""")).ShouldBe(DraftSaveOutcome.Saved);

        // U13: no ownership transfer in V1. The store reports why and writes nothing (the handler turns it into a rejection).
        (await SaveAsync(services, Guid.CreateVersion7(), second.Id, store.Session.Id, """{"lines":[{"productId":"b","quantity":9}]}"""))
            .ShouldBe(DraftSaveOutcome.OwnedByAnotherUser);
        (await SaveAsync(services, Guid.CreateVersion7(), store.Owner.Id, null, """{"lines":[]}"""))
            .ShouldBe(DraftSaveOutcome.OwnedByAnotherUser, "not even the Owner takes it over");

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT cart_id || '|' || user_id || '|' || payload::text FROM pos.checkout_drafts"))
            .ShouldBe($"{cart}|{first.Id}|{{\"lines\": []}}");

        // The owning cashier can still save over it.
        (await SaveAsync(services, cart, first.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":1}]}""")).ShouldBe(DraftSaveOutcome.Saved);
        (await app.ScalarAsync<string>("SELECT payload #>> '{lines,0,productId}' FROM pos.checkout_drafts")).ShouldBe("a");
    }

    [Fact]
    public async Task Invalid_drafts_are_rejected_before_and_by_the_database()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        await using (var scope = services.Scope())
        {
            using var array = JsonDocument.Parse("[]");
            using var obj = JsonDocument.Parse("{}");
            await Should.ThrowAsync<ArgumentException>(() => scope.Drafts.UpsertAsync(
                new CheckoutDraft("lane2", Guid.CreateVersion7(), owner.Id, null, obj.RootElement.Clone(), 1, services.Now()), Ct));
            await Should.ThrowAsync<ArgumentException>(() => scope.Drafts.UpsertAsync(
                new CheckoutDraft(CheckoutDraft.MainTerminal, Guid.CreateVersion7(), owner.Id, null, array.RootElement.Clone(), 1, services.Now()), Ct));
            await Should.ThrowAsync<ArgumentException>(() => scope.Drafts.UpsertAsync(
                new CheckoutDraft(CheckoutDraft.MainTerminal, Guid.CreateVersion7(), owner.Id, null, obj.RootElement.Clone(), 0, services.Now()), Ct));
        }

        await using var app = await db.OpenAppAsync();
        const string insert = """
            INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, payload, payload_version, updated_at)
            VALUES (@terminal, gen_random_uuid(), @user, @payload::jsonb, @version, now())
            """;
        await app.ShouldViolateCheckAsync(insert, "ck_checkout_drafts_terminal_id", new { terminal = "lane2", user = owner.Id, payload = "{}", version = 1 });
        await app.ShouldViolateCheckAsync(insert, "ck_checkout_drafts_payload_object", new { terminal = "main", user = owner.Id, payload = "[]", version = 1 });
        await app.ShouldViolateCheckAsync(insert, "ck_checkout_drafts_payload_version_positive", new { terminal = "main", user = owner.Id, payload = "{}", version = 0 });
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.checkout_drafts")).ShouldBe(0);
    }

    [Fact]
    public async Task The_upsert_runs_inside_the_command_transaction_and_deleting_nothing_is_a_no_op()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();

        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            using var payload = JsonDocument.Parse("{}");
            (await scope.Drafts.UpsertAsync(new CheckoutDraft(CheckoutDraft.MainTerminal, Guid.CreateVersion7(), owner.Id, null,
                payload.RootElement.Clone(), 1, services.Now()), Ct)).ShouldBe(DraftSaveOutcome.Saved);
            (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull("visible to its own transaction");
            await transaction.RollbackAsync(Ct);
        }

        await using (var scope = services.Scope())
        {
            (await scope.Drafts.GetAsync(Ct)).ShouldBeNull("rolled back with the command");
            scope.Drafts.Delete();
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }
    }

    [Fact]
    public async Task Completing_the_sale_deletes_the_draft_and_a_late_autosave_of_that_cart_writes_nothing()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var cart = Guid.CreateVersion7();
        (await SaveAsync(services, cart, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":1}]}""")).ShouldBe(DraftSaveOutcome.Saved);

        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)], cart);

        await using (var scope = services.Scope())
        {
            (await scope.Drafts.GetAsync(Ct)).ShouldBeNull();
        }

        // Review B5: the stale-save guard is inside the upsert statement, not a separate check-then-write.
        (await SaveAsync(services, cart, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":2}]}"""))
            .ShouldBe(DraftSaveOutcome.CartAlreadyCompleted);
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.checkout_drafts")).ShouldBe(0);

        // The next cart saves normally.
        (await SaveAsync(services, Guid.CreateVersion7(), store.Owner.Id, store.Session.Id, """{"lines":[]}""")).ShouldBe(DraftSaveOutcome.Saved);
    }

    [Fact]
    public async Task A_late_older_autosave_never_overwrites_a_newer_draft()
    {
        // Review B4: autosaves can complete out of order; updated_at decides, inside the upsert.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var cart = Guid.CreateVersion7();
        var newer = services.Now().AddSeconds(10);

        (await SaveAsync(services, cart, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":5}]}""", updatedAt: newer))
            .ShouldBe(DraftSaveOutcome.Saved);
        (await SaveAsync(services, cart, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":4}]}""", updatedAt: newer.AddSeconds(-1)))
            .ShouldBe(DraftSaveOutcome.Stale);

        await using (var scope = services.Scope())
        {
            var draft = (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull();
            draft.UpdatedAt.ShouldBe(newer);
            draft.Payload.GetProperty("lines")[0].GetProperty("quantity").GetInt32().ShouldBe(5);
        }

        (await SaveAsync(services, cart, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":6}]}""", updatedAt: newer.AddSeconds(1)))
            .ShouldBe(DraftSaveOutcome.Saved);
    }

    [Fact]
    public async Task A_new_cart_of_the_same_owner_is_never_refused_as_stale()
    {
        // The freshness guard compares timestamps within one cart's autosave sequence only: a fresh cart with an earlier
        // timestamp (clock correction, skew) replaces the stored draft of the previous cart.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var later = services.Now().AddMinutes(5);
        (await SaveAsync(services, Guid.CreateVersion7(), store.Owner.Id, store.Session.Id, """{"lines":[]}""", updatedAt: later))
            .ShouldBe(DraftSaveOutcome.Saved);

        var fresh = Guid.CreateVersion7();
        (await SaveAsync(services, fresh, store.Owner.Id, store.Session.Id, """{"lines":[{"productId":"a","quantity":1}]}""", updatedAt: later.AddMinutes(-3)))
            .ShouldBe(DraftSaveOutcome.Saved);

        await using var scope = services.Scope();
        var draft = (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull();
        draft.CartId.ShouldBe(fresh);
        draft.UpdatedAt.ShouldBe(later.AddMinutes(-3));
    }

    [Fact]
    public async Task A_leftover_draft_of_a_sold_cart_is_never_offered_and_never_blocks_the_next_save()
    {
        // Review B5: a save that raced with CompleteSale's commit can leave a draft whose cart is already a sale (its
        // statement snapshot could not see the sale). Simulated by writing that row directly after the sale.
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        var cashier = await services.AddUserAsync("cashier1", SystemRoles.CashierId);
        var sale = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await using var app = await db.OpenAppAsync();
        await app.ExecAsync("""
            INSERT INTO pos.checkout_drafts (terminal_id, cart_id, user_id, payload, payload_version, updated_at)
            VALUES ('main', @cart, @user, '{"lines":[]}'::jsonb, 1, @at)
            """, new { cart = sale.Id, user = store.Owner.Id, at = services.Now().AddHours(1) });

        await using (var scope = services.Scope())
        {
            (await scope.Drafts.GetAsync(Ct)).ShouldBeNull("a sold cart is never offered for recovery");
        }

        // Another user, an older timestamp: the leftover still does not block (it is not anyone's live cart).
        var next = Guid.CreateVersion7();
        (await SaveAsync(services, next, cashier.Id, store.Session.Id, """{"lines":[{"productId":"b","quantity":1}]}""")).ShouldBe(DraftSaveOutcome.Saved);
        (await app.ScalarAsync<string>("SELECT cart_id || '|' || user_id FROM pos.checkout_drafts")).ShouldBe($"{next}|{cashier.Id}");
        await using (var scope = services.Scope())
        {
            (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull().CartId.ShouldBe(next);
        }
    }

    private static async Task<DraftSaveOutcome> SaveAsync(
        IServiceProvider services, Guid cartId, Guid userId, Guid? sessionId, string json, int version = 1, DateTimeOffset? updatedAt = null)
    {
        await using var scope = services.Scope();
        using var payload = JsonDocument.Parse(json);
        return await scope.Drafts.UpsertAsync(new CheckoutDraft(
            CheckoutDraft.MainTerminal, cartId, userId, sessionId, payload.RootElement.Clone(), version, updatedAt ?? services.Now()), Ct);
    }

    private static async Task<string> BusinessStateAsync(TestDatabase db)
    {
        await using var owner = await db.OpenOwnerAsync();
        return await owner.ScalarAsync<string>("""
            SELECT concat_ws('|',
                (SELECT string_agg(document_type || '=' || next_number, ',' ORDER BY document_type) FROM pos.document_counters),
                (SELECT string_agg(product_id || '=' || quantity_on_hand, ',' ORDER BY product_id) FROM pos.inventory_items),
                (SELECT count(*) FROM pos.stock_movements), (SELECT count(*) FROM pos.cash_movements),
                (SELECT count(*) FROM pos.sales), (SELECT count(*) FROM pos.payments), (SELECT count(*) FROM pos.audit_logs),
                (SELECT string_agg(id || '=' || status, ',') FROM pos.cash_sessions))
            """);
    }
}
