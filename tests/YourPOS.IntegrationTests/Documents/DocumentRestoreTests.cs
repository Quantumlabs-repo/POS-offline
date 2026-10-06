using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Documents;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Documents;

/// <summary>
/// Document numbers across a restore of an older backup (U2, U2-R; DATABASE.md §6, BACKUP-RESTORE.md §6 step 7).
/// Phase 2 ships no restore routine (Phase 14); these tests simulate the restore at the database level and apply the
/// documented carry-forward (<c>next_number = GREATEST(restored, replaced)</c> plus a <c>RESTORE</c> retirement row, or
/// the P2-1 disaster recovery floor plus a <c>DISASTER_RECOVERY</c> row,
/// written as <c>yourpos_owner</c>) to prove the schema, grants, allocator and reconciliation support it.
/// </summary>
public sealed class DocumentRestoreTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task After_a_restore_the_lost_range_is_retired_explained_and_never_reissued()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();

        // Backup point after sale 1; sales 2 and 3 happen afterwards and are lost by the restore.
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await using var owner = await db.OpenOwnerAsync();
        var backupCounter = await owner.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'");
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        var replacedCounter = await owner.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'");
        (backupCounter, replacedCounter).ShouldBe((2L, 4L));

        // Simulated restore of the backup: the later documents disappear and the counter returns to its backup value.
        await RestoreToSaleAsync(owner, lastKeptNumber: 1, backupCounter);

        // Without the carry-forward the restored counter would hand out number 2 again: that is what the routine prevents.
        (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale).IsConsistent.ShouldBeTrue(
            "a plain restore looks consistent on its own, which is why the routine must carry the counter forward");

        // The documented carry-forward, as the owner-role restore routine performs it.
        await owner.ExecAsync("""
            UPDATE pos.document_counters SET next_number = GREATEST(next_number, @replaced) WHERE document_type = 'SALE';
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), 'SALE', @restored, @replaced - 1, 'RESTORE', now());
            """, new { replaced = replacedCounter, restored = backupCounter });

        var report = (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale);
        report.IsConsistent.ShouldBeTrue();
        report.ShouldBe(new DocumentNumberReconciliation(DocumentKind.Sale, 4, 1, 1, 2, 3, 0, 0));

        // The next sale continues after the highest number ever issued; 2 and 3 are never reused.
        var next = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        next.Number.ShouldBe(4);
        (await ReconcileAsync(services)).ShouldAllBe(row => row.IsConsistent);

        // The gap stays explained and auditable: the retirement row is readable but not writable by the app role.
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT document_type || ':' || first_number || '-' || last_number || ':' || reason FROM pos.document_number_retirements"))
            .ShouldBe("SALE:2-3:RESTORE");
        await app.ShouldBeDeniedAsync("INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at) VALUES (gen_random_uuid(), 'SALE', 9, 9, 'RESTORE', now())");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.document_number_retirements");
        await app.ShouldBeDeniedAsync("UPDATE pos.document_number_retirements SET last_number = 2");
    }

    [Fact]
    public async Task A_disaster_recovery_continues_above_the_owner_supplied_number_and_retires_the_gap()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();

        // Backup point after sale 1; sales 2 and 3 are lost with the machine, and so is the protected mark.
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await using var owner = await db.OpenOwnerAsync();
        var backupCounter = await owner.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'");
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await RestoreToSaleAsync(owner, lastKeptNumber: 1, backupCounter);

        // Recovery floor = MAX(restored DB 1, backup watermark 1, Owner-entered 5): the Owner is unsure and goes higher.
        const long ownerLastIssued = 5;
        await owner.ExecAsync("""
            UPDATE pos.document_counters SET next_number = GREATEST(next_number, @floor + 1) WHERE document_type = 'SALE';
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), 'SALE', @restored, @floor, 'DISASTER_RECOVERY', now());
            """, new { floor = ownerLastIssued, restored = backupCounter });

        (await ReconcileAsync(services)).ShouldAllBe(row => row.IsConsistent);
        var next = await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        next.Number.ShouldBe(ownerLastIssued + 1, "a possibly issued number is never reused; 2–5 are a documented gap");
        (await ReconcileAsync(services)).ShouldAllBe(row => row.IsConsistent);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT document_type || ':' || first_number || '-' || last_number || ':' || reason FROM pos.document_number_retirements"))
            .ShouldBe("SALE:2-5:DISASTER_RECOVERY");
        await app.ShouldBeDeniedAsync("INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at) VALUES (gen_random_uuid(), 'SALE', 9, 9, 'DISASTER_RECOVERY', now())");
    }

    [Fact]
    public async Task A_restored_counter_left_behind_the_documents_is_detected()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var store = await services.SeedStoreAsync();
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);
        await SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]);

        // A restore that rewound only the counter (documents kept) would make the allocator collide with sale 2.
        await using var owner = await db.OpenOwnerAsync();
        await owner.ExecAsync("UPDATE pos.document_counters SET next_number = 2 WHERE document_type = 'SALE'");
        (await ReconcileAsync(services)).Single(row => row.Kind == DocumentKind.Sale).IsConsistent.ShouldBeFalse();

        // And the unique sale number still refuses the reuse.
        await Should.ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(
            () => SaleScenario.CompleteAsync(services, store.Owner.Id, [new SaleLine(store.ProductA.Id, 1m)]));
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pos.sales")).ShouldBe(2);
        (await owner.ScalarAsync<long>("SELECT next_number FROM pos.document_counters WHERE document_type = 'SALE'")).ShouldBe(2, "the failed sale consumed nothing");
    }

    [Fact]
    public async Task Retirement_ranges_are_validated_by_the_database()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var owner = await db.OpenOwnerAsync();
        const string insert = """
            INSERT INTO pos.document_number_retirements (id, document_type, first_number, last_number, reason, retired_at)
            VALUES (gen_random_uuid(), @type, @first, @last, @reason, now())
            """;
        await owner.ShouldFailAsync(insert, Npgsql.PostgresErrorCodes.CheckViolation, args: new { type = "SALE", first = 3L, last = 2L, reason = "RESTORE" });
        await owner.ShouldFailAsync(insert, Npgsql.PostgresErrorCodes.CheckViolation, args: new { type = "SALE", first = 0L, last = 2L, reason = "RESTORE" });
        await owner.ShouldFailAsync(insert, Npgsql.PostgresErrorCodes.CheckViolation, args: new { type = "SALE", first = 1L, last = 1L, reason = "MANUAL" });
        await owner.ShouldFailAsync(insert, Npgsql.PostgresErrorCodes.ForeignKeyViolation, args: new { type = "INVOICE", first = 1L, last = 1L, reason = "RESTORE" });
        (await owner.ScalarAsync<long>("SELECT count(*) FROM pos.document_number_retirements")).ShouldBe(0);
    }

    /// <summary>Deletes every sale after <paramref name="lastKeptNumber"/> (with its rows) and rewinds the counter.</summary>
    private static Task RestoreToSaleAsync(Npgsql.NpgsqlConnection owner, long lastKeptNumber, long counter) => owner.ExecAsync("""
        DELETE FROM pos.stock_movements
         WHERE sale_item_id IN (SELECT si.id FROM pos.sale_items si JOIN pos.sales s ON s.id = si.sale_id WHERE s.sale_number > @kept);
        DELETE FROM pos.payments WHERE sale_id IN (SELECT id FROM pos.sales WHERE sale_number > @kept);
        DELETE FROM pos.sale_items WHERE sale_id IN (SELECT id FROM pos.sales WHERE sale_number > @kept);
        DELETE FROM pos.sales WHERE sale_number > @kept;
        UPDATE pos.inventory_items i SET quantity_on_hand = COALESCE((SELECT sum(m.quantity_change) FROM pos.stock_movements m WHERE m.product_id = i.product_id), 0);
        UPDATE pos.document_counters SET next_number = @counter WHERE document_type = 'SALE';
        """, new { kept = lastKeptNumber, counter });

    private static async Task<IReadOnlyList<DocumentNumberReconciliation>> ReconcileAsync(IServiceProvider services)
    {
        await using var scope = services.Scope();
        return await scope.Integrity.ReconcileDocumentNumbersAsync(Ct);
    }
}
