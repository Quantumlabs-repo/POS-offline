using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Domain.Catalog;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Catalog;

/// <summary>
/// Store-wide uniqueness of barcodes, SKUs (case-insensitive) and category names (case-insensitive) through the real
/// dispatcher: the handler pre-check answers Conflict, and the unique indexes are the backstop when two commands race
/// past it (ARCHITECTURE §13.2 translation).
/// </summary>
public sealed class CatalogUniquenessTests(PostgresFixture postgres)
{
    private static readonly TimeSpan CompletionLimit = LockWaits.FailureTimeout;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_barcode_another_product_carries_is_a_duplicate_conflict()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        await host.CreateProductAsync("Cola 330ml", barcodes: "5449000000996");
        var other = await host.CreateProductAsync("Cola Zero 330ml");

        ShouldBeConflict(await host.SendAsync(new AddBarcodeCommand(other, " 5449000000996 ")), CatalogErrors.DuplicateBarcode);
        ShouldBeConflict(
            await host.SendAsync(new CreateProductCommand("Cola copy", null, null, SaleUnit.Each, 1m, null, null, ["5449000000996"])),
            CatalogErrors.DuplicateBarcode);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.barcodes WHERE code = '5449000000996'")).ShouldBe(1);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.products WHERE name = 'Cola copy'")).ShouldBe(0);
    }

    [Fact]
    public async Task Two_concurrent_add_barcode_commands_for_one_code_admit_exactly_one()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Owner);
        var first = await host.CreateProductAsync("Water 1L");
        var second = await host.CreateProductAsync("Water 1.5L");

        // Hold the barcode's unique-index slot with an uncommitted insert for a third product: both commands pass their
        // pre-check (the row is invisible to them) and then block on the index entry. Rolling the holder back lets the
        // first one in; the second then hits ux_barcodes_code and must be translated to Conflict DuplicateBarcode.
        await using var owner = await db.OpenOwnerAsync();
        var holderProduct = await host.CreateProductAsync("Holder");
        await using var holder = await owner.BeginTransactionAsync(Ct);
        await owner.ExecAsync(
            "INSERT INTO pos.barcodes (id, product_id, code, created_at) VALUES (gen_random_uuid(), @p, 'RACE-1', now())", new { p = holderProduct });

        var commands = new[] { first, second }.Select(id => Task.Run(() => host.SendAsync(new AddBarcodeCommand(id, "RACE-1")), Ct)).ToArray();
        await db.WaitForLockWaitersAsync(2, commands);
        await holder.RollbackAsync(Ct);

        var results = await Task.WhenAll(commands).WaitAsync(CompletionLimit, Ct);
        results.Count(result => result.IsSuccess).ShouldBe(1);
        var loser = results.Single(result => result.IsFailure);
        ShouldBeConflict(loser, CatalogErrors.DuplicateBarcode);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.barcodes WHERE code = 'RACE-1'")).ShouldBe(1);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.audit_logs WHERE event_type = 'product.barcode_added'")).ShouldBe(1);
    }

    [Fact]
    public async Task A_sku_differing_only_in_case_is_a_duplicate_conflict()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var existing = await host.CreateProductAsync("Soap", sku: "soap-100");
        var other = await host.CreateProductAsync("Shampoo", sku: "SHAMP-1");

        ShouldBeConflict(
            await host.SendAsync(new CreateProductCommand("Soap 2", "SOAP-100", null, SaleUnit.Each, 1m, null, null, null)),
            CatalogErrors.DuplicateSku);
        ShouldBeConflict(
            await host.SendAsync(new UpdateProductCommand(other, "Shampoo", "Soap-100", null, SaleUnit.Each, 0m, null)),
            CatalogErrors.DuplicateSku);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.products WHERE lower(sku) = 'soap-100'")).ShouldBe(1);
        (await app.ScalarAsync<string>("SELECT sku FROM pos.products WHERE id = @id", new { id = existing })).ShouldBe("SOAP-100");
    }

    [Fact]
    public async Task A_category_name_differing_only_in_case_is_a_duplicate_conflict()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        await host.SendOkAsync(new CreateCategoryCommand("Beverages"));
        var snacks = await host.SendOkAsync(new CreateCategoryCommand("Snacks"));

        ShouldBeConflict(await host.SendAsync(new CreateCategoryCommand("  BEVERAGES ")), CatalogErrors.DuplicateCategoryName);
        ShouldBeConflict(await host.SendAsync(new UpdateCategoryCommand(snacks, "beverages")), CatalogErrors.DuplicateCategoryName);

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.categories WHERE lower(name) = 'beverages'")).ShouldBe(1);
    }

    private static void ShouldBeConflict<T>(Result<T> result, string code)
    {
        result.IsFailure.ShouldBeTrue("the command must fail");
        result.Error!.Category.ShouldBe(ErrorCategory.Conflict, result.Error.ToString());
        result.Error.Code.ShouldBe(code);
    }
}
