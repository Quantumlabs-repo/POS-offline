using YourPOS.Domain.Common;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Catalog;

/// <summary>
/// Barcodes are owned by their product (DATABASE.md §3.1, §2.6): EF maps the relationship ClientCascade so a removed
/// barcode is persisted as a DELETE, while the database keeps <c>fk_barcodes_products_product_id</c> ON DELETE RESTRICT
/// and products are never deleted at all (no DELETE grant, NeverDeleted policy).
/// </summary>
public sealed class BarcodePersistenceTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Removing_a_barcode_from_the_product_deletes_its_row()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Scanned", 1m, null, "5901234123457", "4006381333931");

        await using (var scope = services.Scope())
        {
            var loaded = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
            loaded.Barcodes.Count.ShouldBe(2);
            loaded.RemoveBarcode(BarcodeValue.Parse("5901234123457"), services.Now()).IsSuccess.ShouldBeTrue();
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("SELECT code FROM pos.barcodes WHERE product_id = @p", new { p = product.Id })).ShouldBe(["4006381333931"]);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.products WHERE id = @p", new { p = product.Id })).ShouldBe(1);

        // The freed code can be assigned again (store-wide unique only among existing rows).
        await using (var scope = services.Scope())
        {
            (await scope.Products.BarcodeExistsAsync(BarcodeValue.Parse("5901234123457"), Ct)).ShouldBeFalse();
            var loaded = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
            loaded.AddBarcode(BarcodeValue.Parse("5901234123457"), services.Now()).IsSuccess.ShouldBeTrue();
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.barcodes WHERE product_id = @p", new { p = product.Id })).ShouldBe(2);
    }

    [Fact]
    public async Task A_product_with_barcodes_cannot_be_deleted()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var product = await services.AddProductAsync("Kept", 1m, null, "5901234123457");

        // Application layer: products are NeverDeleted (ImmutableEntityInterceptor).
        await using (var scope = services.Scope())
        {
            var loaded = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
            scope.Context.Products.Remove(loaded);
            await Should.ThrowAsync<InvalidOperationException>(() => scope.UnitOfWork.SaveChangesAsync(Ct));
        }

        // Grants: the app role holds no DELETE on products.
        await using var app = await db.OpenAppAsync();
        await app.ShouldBeDeniedAsync("DELETE FROM pos.products WHERE id = @p", new { p = product.Id });

        // Schema: even the owner is stopped by the RESTRICT foreign key (the inventory row is removed first so that the
        // barcode FK is the only one left in the way).
        await using var owner = await db.OpenOwnerAsync();
        await using var transaction = await owner.BeginTransactionAsync(Ct);
        await owner.ExecAsync("DELETE FROM pos.inventory_items WHERE product_id = @p", new { p = product.Id });
        await owner.ShouldFailAsync("DELETE FROM pos.products WHERE id = @p", Npgsql.PostgresErrorCodes.ForeignKeyViolation,
            "fk_barcodes_products_product_id", new { p = product.Id });
        await transaction.RollbackAsync(Ct);

        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.barcodes WHERE product_id = @p", new { p = product.Id })).ShouldBe(1);
    }
}
