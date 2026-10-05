using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Inventory;
using YourPOS.Infrastructure.Logging;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Audit;

/// <summary>
/// Audit persistence (ARCHITECTURE §9.2, SECURITY.md §13, DATABASE.md §3.10): staged rows share the fate of the business
/// transaction, the independent writer commits on its own, metadata is language-neutral jsonb that round-trips any
/// script, and <c>audit_logs</c> is append-only for the app role.
/// </summary>
public sealed class AuditPersistenceTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Staged_entries_commit_with_the_business_transaction_and_vanish_on_rollback()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();

        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var category = Category.Create("Rolled back", services.Now());
            scope.Context.Categories.Add(category);
            scope.Audit.Stage(TestData.Audit("category.created", category.Id));
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.RollbackAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs")).ShouldBe(0);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.categories")).ShouldBe(0);

        Guid committed;
        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            var category = Category.Create("Committed", services.Now());
            committed = category.Id;
            scope.Context.Categories.Add(category);
            scope.Audit.Stage(TestData.Audit("category.created", category.Id));
            await scope.UnitOfWork.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        (await app.ScalarAsync<string>("SELECT event_type || '|' || outcome || '|' || entity_type || '|' || entity_id FROM pos.audit_logs"))
            .ShouldBe($"category.created|SUCCESS|Test|{committed}");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.categories WHERE id = @committed", new { committed })).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_SaveChanges_takes_the_staged_entry_with_it()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await services.AddCategoryAsync("Drinks");

        await using (var scope = services.Scope())
        {
            scope.Context.Categories.Add(Category.Create("DRINKS", services.Now()));
            scope.Audit.Stage(TestData.Audit("category.created"));
            await Should.ThrowAsync<DbUpdateException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs")).ShouldBe(0);
    }

    [Fact]
    public async Task The_independent_writer_commits_alone_while_the_command_rolls_back()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var user = new TestCurrentUser();
        var services = db.CreateServices(currentUser: user);
        var owner = await services.AddOwnerAsync();
        user.UserId = owner.Id;

        await using (var scope = services.Scope())
        {
            await using var transaction = await scope.UnitOfWork.BeginTransactionAsync(Ct);
            scope.Context.Categories.Add(Category.Create("Never", services.Now()));
            scope.Audit.Stage(TestData.Audit("category.created"));
            await scope.UnitOfWork.SaveChangesAsync(Ct);

            // Written on its own connection while the command transaction is still open, then the command rolls back.
            await scope.Get<IIndependentAuditWriter>().WriteAsync(
                new AuditEntry("permission.denied", null, null, new Dictionary<string, object?> { ["permission"] = "catalog.manage" }), Ct);
            await transaction.RollbackAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("""
            SELECT event_type || '|' || outcome || '|' || (user_id = @user)::text || '|' || (session_id = @session)::text || '|' || (metadata ->> 'permission')
            FROM pos.audit_logs
            """, new { user = owner.Id, session = user.SessionValue })).ShouldBe(["permission.denied|DENIED|true|true|catalog.manage"]);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.categories")).ShouldBe(0);
    }

    [Fact]
    public async Task Metadata_is_jsonb_that_round_trips_arabic_and_value_types_and_masks_secrets()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();

        await using (var scope = services.Scope())
        {
            scope.Audit.Stage(TestData.Audit("product.price_changed", Guid.CreateVersion7(), new Dictionary<string, object?>
            {
                ["productName"] = "أحمد للتجارة — Café",
                ["oldPrice"] = new Money(12.5m),
                ["newPrice"] = new Money(13.0001m),
                ["quantity"] = new Quantity(1.25m),
                ["movementType"] = StockMovementType.InitialStock,
                ["sku"] = Sku.Parse("ABC-1"),
                ["passwordHash"] = "$argon2id$secret",
                ["note"] = null,
            }));
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT jsonb_typeof(metadata) FROM pos.audit_logs")).ShouldBe("object");
        (await app.ScalarAsync<string>("""
            SELECT concat_ws('|', metadata ->> 'productName', (metadata -> 'oldPrice')::numeric, (metadata -> 'newPrice')::numeric,
                             jsonb_typeof(metadata -> 'quantity'), metadata ->> 'movementType', metadata ->> 'sku',
                             metadata ->> 'passwordHash', jsonb_typeof(metadata -> 'note'), metadata ->> 'actor')
            FROM pos.audit_logs
            """)).ShouldBe($"أحمد للتجارة — Café|12.5|13.0001|number|INITIAL_STOCK|ABC-1|{SensitivePropertyNames.Mask}|null|system");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE metadata @> @probe::jsonb", new { probe = """{"productName":"أحمد للتجارة — Café"}""" }))
            .ShouldBe(1, "jsonb containment on Arabic text");
        (await app.ScalarAsync<bool>("SELECT user_id IS NULL AND session_id IS NULL FROM pos.audit_logs")).ShouldBeTrue("system events have no actor");
    }

    [Fact]
    public async Task Audit_rows_cannot_be_changed_or_removed_by_the_app()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        await using (var scope = services.Scope())
        {
            scope.Audit.Stage(TestData.Audit("category.created"));
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        await app.ShouldBeDeniedAsync("UPDATE pos.audit_logs SET event_type = 'category.renamed'");
        await app.ShouldBeDeniedAsync("DELETE FROM pos.audit_logs");
        await app.ShouldBeDeniedAsync("TRUNCATE pos.audit_logs");

        // The EF layer refuses before the database is reached (ImmutableEntityInterceptor, DATABASE.md §5).
        await using (var scope = services.Scope())
        {
            var row = await scope.Context.AuditLogs.SingleAsync(Ct);
            scope.Context.AuditLogs.Remove(row);
            await Should.ThrowAsync<InvalidOperationException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
        }

        (await app.ScalarAsync<string>("SELECT event_type FROM pos.audit_logs")).ShouldBe("category.created");
    }
}
