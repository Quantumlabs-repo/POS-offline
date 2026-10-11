using YourPOS.Application.Authorization;
using YourPOS.Application.Catalog;
using YourPOS.Application.Common;
using YourPOS.Application.Inventory;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Catalog;

/// <summary>
/// The catalog read side through the dispatcher and the real indexes (U1, DATABASE.md §3.1): Arabic-aware search where
/// every spelling variant finds the others, SKU / barcode matches and ranking, inactive filtering, the 1–2 character
/// prefix fallback, the Products list (filter, sort, paging, low stock with D11 defaults) and the product details.
/// </summary>
public sealed class CatalogQueryTests(PostgresFixture postgres)
{
    public static TheoryData<string[]> SpellingGroups => new()
    {
        new[] { "أحمد", "إحمد", "آحمد", "احمد" },          // alef variants
        new[] { "مدرسة", "مدرسه" },                        // taa marbuta
        new[] { "مستشفى", "مستشفي" },                      // alef maqsura
        new[] { "قهوة", "قهـــوة", "قَهْوَة" },              // tatweel and diacritics
        new[] { "Nescafe GOLD", "nescafe gold", "NESCAFE Gold" }, // Latin case
    };

    [Theory]
    [MemberData(nameof(SpellingGroups))]
    public async Task Every_spelling_variant_finds_every_other(string[] spellings)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var ids = new List<Guid>();
        foreach (var spelling in spellings)
        {
            ids.Add(await host.CreateProductAsync(spelling + " " + ids.Count));
        }

        await host.CreateProductAsync("Unrelated");
        await host.CreateProductAsync("محمود");

        foreach (var term in spellings)
        {
            var found = await host.QueryOkAsync(new SearchProductsQuery(term));
            found.Select(row => row.ProductId).ShouldBe(ids, ignoreOrder: true, $"term '{term}'");
        }
    }

    [Fact]
    public async Task Sku_fragments_match_and_an_exact_barcode_ranks_first()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var bySku = await host.CreateProductAsync("Aardvark plush", sku: "TOY-778899");
        var byName = await host.CreateProductAsync("Abacus 778899 edition");
        var byBarcode = await host.CreateProductAsync("Zebra mug", barcodes: "778899");

        (await host.QueryOkAsync(new SearchProductsQuery("y-7788"))).Select(row => row.ProductId).ShouldBe([bySku], "case-insensitive SKU fragment");

        var ranked = await host.QueryOkAsync(new SearchProductsQuery("778899"));
        ranked.Select(row => row.ProductId).ShouldBe([byBarcode, bySku, byName], "barcode first, then the name/SKU matches by name");

        var exactSku = await host.QueryOkAsync(new SearchProductsQuery("toy-778899"));
        exactSku[0].ProductId.ShouldBe(bySku, "an exact SKU ranks before other matches");
    }

    [Fact]
    public async Task Inactive_products_are_found_only_when_asked_for()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var active = await host.CreateProductAsync("Lemon juice");
        var inactive = await host.CreateProductAsync("Lemon soda");
        await host.SendOkAsync(new SetProductActiveCommand(inactive, false));

        (await host.QueryOkAsync(new SearchProductsQuery("lemon"))).Select(row => row.ProductId).ShouldBe([active]);
        var all = await host.QueryOkAsync(new SearchProductsQuery("lemon", IncludeInactive: true));
        all.Select(row => row.ProductId).ShouldBe([active, inactive]);
        all.Single(row => row.ProductId == inactive).IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task One_and_two_character_terms_match_name_prefixes_only()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var tomato = await host.CreateProductAsync("Tomato");
        var tortilla = await host.CreateProductAsync("Tortilla");
        await host.CreateProductAsync("Potato");
        var batata = await host.CreateProductAsync("بطاطا");
        await host.CreateProductAsync("ابطال");

        (await host.QueryOkAsync(new SearchProductsQuery("TO"))).Select(row => row.ProductId).ShouldBe([tomato, tortilla]);
        (await host.QueryOkAsync(new SearchProductsQuery("t"))).Select(row => row.ProductId).ShouldBe([tomato, tortilla]);
        (await host.QueryOkAsync(new SearchProductsQuery("بط"))).Select(row => row.ProductId).ShouldBe([batata]);
        (await host.QueryOkAsync(new SearchProductsQuery("   "))).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_product_list_filters_sorts_pages_and_reports_low_stock_with_the_store_default()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var dairy = await host.SendOkAsync(new CreateCategoryCommand("Dairy"));
        var alpha = await host.CreateProductAsync("Alpha", price: 1m, categoryId: dairy);
        var bravo = await host.CreateProductAsync("Bravo", price: 2m, categoryId: dairy);
        var charlie = await host.CreateProductAsync("Charlie", price: 3m, minStock: 10m);
        var delta = await host.CreateProductAsync("Delta", price: 4m, minStock: 2m);
        var echo = await host.CreateProductAsync("Echo", price: 5m);
        await host.AdjustAsync(alpha, StockAdjustmentKind.InitialStock, 6m, unitCost: 1m);
        await host.AdjustAsync(bravo, StockAdjustmentKind.InitialStock, 5m, unitCost: 1m);
        await host.AdjustAsync(charlie, StockAdjustmentKind.InitialStock, 8m, unitCost: 1m);
        await host.AdjustAsync(delta, StockAdjustmentKind.InitialStock, 3m, unitCost: 1m);
        await host.SendOkAsync(new SetProductActiveCommand(echo, false));

        var first = await host.QueryOkAsync(new ListProductsQuery(PageSize: 3));
        first.TotalCount.ShouldBe(4, "Active is the default status filter");
        first.PageCount.ShouldBe(2);
        first.Items.Select(row => row.ProductId).ShouldBe([alpha, bravo, charlie]);
        var second = await host.QueryOkAsync(new ListProductsQuery(PageSize: 3, Page: 2));
        second.Items.Select(row => row.ProductId).ShouldBe([delta]);
        second.TotalCount.ShouldBe(4);
        (await host.QueryOkAsync(new ListProductsQuery(PageSize: 3, Page: 3))).Items.ShouldBeEmpty();

        (await host.QueryOkAsync(new ListProductsQuery(SortBy: ProductSortField.SalePrice, Direction: YourPOS.Application.Common.SortDirection.Descending, Status: ProductStatusFilter.All)))
            .Items.Select(row => row.ProductId).ShouldBe([echo, delta, charlie, bravo, alpha]);
        (await host.QueryOkAsync(new ListProductsQuery(SortBy: ProductSortField.QuantityOnHand)))
            .Items.Select(row => row.ProductId).ShouldBe([delta, bravo, alpha, charlie]);
        (await host.QueryOkAsync(new ListProductsQuery(Status: ProductStatusFilter.Inactive))).Items.Select(row => row.ProductId).ShouldBe([echo]);
        (await host.QueryOkAsync(new ListProductsQuery(CategoryId: dairy))).Items.Select(row => row.ProductId).ShouldBe([alpha, bravo]);
        (await host.QueryOkAsync(new ListProductsQuery(Term: "ALP"))).Items.Select(row => row.ProductId).ShouldBe([alpha]);

        // D11: Bravo (5 ≤ store default 5) and Charlie (8 ≤ own minimum 10) are low; Delta's own minimum 2 overrides the default.
        var low = await host.QueryOkAsync(new ListProductsQuery(LowStockOnly: true));
        low.Items.Select(row => row.ProductId).ShouldBe([bravo, charlie]);
        low.TotalCount.ShouldBe(2);
        low.Items.ShouldAllBe(row => row.IsLowStock);
        low.Items.Select(row => row.EffectiveMinStock).ShouldBe([5m, 10m]);
        var all = (await host.QueryOkAsync(new ListProductsQuery(Status: ProductStatusFilter.All))).Items.ToDictionary(row => row.ProductId);
        all[delta].EffectiveMinStock.ShouldBe(2m);
        all[delta].IsLowStock.ShouldBeFalse();
        all[alpha].IsLowStock.ShouldBeFalse();
        all[echo].IsLowStock.ShouldBeTrue("zero stock is below the default minimum");
        all[alpha].CategoryName.ShouldBe("Dairy");
        all[alpha].QuantityOnHand.ShouldBe(6m);
    }

    [Fact]
    public async Task Product_details_carry_barcodes_category_stock_and_movement_flag()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var host = db.CreateApplicationHost();
        await host.SignInAsNewAsync(SystemRole.Manager);
        var bakery = await host.SendOkAsync(new CreateCategoryCommand("Bakery"));
        var bread = await host.CreateProductAsync("Bread", sku: "br-1", price: 1.25m, categoryId: bakery, barcodes: ["222", "111"]);
        var cake = await host.CreateProductAsync("Cake");
        await host.AdjustAsync(bread, StockAdjustmentKind.InitialStock, 12m, unitCost: 0.5m);

        var details = await host.QueryOkAsync(new GetProductDetailsQuery(bread));
        details.Name.ShouldBe("Bread");
        details.Sku.ShouldBe("BR-1");
        details.CategoryId.ShouldBe(bakery);
        details.CategoryName.ShouldBe("Bakery");
        details.SalePrice.ShouldBe(1.25m);
        details.Barcodes.ShouldBe(["111", "222"]);
        details.QuantityOnHand.ShouldBe(12m);
        details.HasStockMovements.ShouldBeTrue();
        details.MinStock.ShouldBeNull();
        details.EffectiveMinStock.ShouldBe(5m);
        details.AverageCost.ShouldBe(0.5m);

        var empty = await host.QueryOkAsync(new GetProductDetailsQuery(cake));
        empty.HasStockMovements.ShouldBeFalse();
        empty.Barcodes.ShouldBeEmpty();
        empty.CategoryName.ShouldBeNull();
        empty.QuantityOnHand.ShouldBe(0m);

        var missing = await host.QueryAsync(new GetProductDetailsQuery(Guid.CreateVersion7()));
        missing.Error!.Category.ShouldBe(ErrorCategory.NotFound);
    }
}
