using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Persistence;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Search;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Catalog;

/// <summary>
/// Search and bilingual text (U1; DATABASE.md §2.1, §3.1 "Arabic-aware search", §3.8): pg_trgm lives in schema
/// <c>ext</c>, the normalized <c>search_name</c> LIKE search is served by the trigram index, Arabic spelling variants
/// match each other, Arabic text round-trips unchanged in text and jsonb columns, and users.preferred_language is
/// limited to en/ar.
/// </summary>
public sealed class SearchAndLanguageTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pg_trgm_lives_in_ext_and_nowhere_else()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT extnamespace::regnamespace::text FROM pg_extension WHERE extname = 'pg_trgm'")).ShouldBe("ext");
        (await app.ListAsync<string>("""
            SELECT DISTINCT n.nspname::text FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE p.proname IN ('similarity', 'gin_extract_query_trgm', 'show_trgm') ORDER BY 1
            """)).ShouldBe(["ext"]);
        (await app.ScalarAsync<float>("SELECT ext.similarity('قهوة', 'قهوه')")).ShouldBeGreaterThan(0f, "the app role can use the qualified functions");
    }

    [Fact]
    public async Task A_contains_search_on_search_name_uses_the_trigram_index()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""
                INSERT INTO pos.products (id, name, search_name, sale_unit, sale_price, average_cost, tax_rate_percent, is_active, created_at, updated_at)
                SELECT gen_random_uuid(), 'Item ' || g, 'item ' || g || ' ' || md5(g::text), 'EACH', 1, 0, 0, true, now(), now()
                FROM generate_series(1, 5000) AS g;
                ANALYZE pos.products;
                """);
        }

        var term = SearchTextNormalizer.Normalize("ITEM 4321 ");
        await using var app = await db.OpenAppAsync();
        await using var transaction = await app.BeginTransactionAsync(Ct);
        await app.ExecAsync("SET LOCAL enable_seqscan = off");
        var plan = string.Join('\n', await app.ListAsync<string>(
            "EXPLAIN SELECT id FROM pos.products WHERE search_name LIKE '%' || @term || '%'", new { term }));
        plan.ShouldContain("ix_products_search_name_trgm", Case.Sensitive, plan);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.products WHERE search_name LIKE '%' || @term || '%'", new { term })).ShouldBe(1);
        await transaction.RollbackAsync(Ct);
    }

    [Fact]
    public async Task Normalized_arabic_search_matches_every_alef_spelling()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var hamzaAbove = await services.AddProductAsync("أحمد للتجارة");
        var hamzaBelow = await services.AddProductAsync("إحمد");
        var bare = await services.AddProductAsync("احمد");
        var vowelled = await services.AddProductAsync("أَحْمَـد");
        await services.AddProductAsync("Ahmad");
        await services.AddProductAsync("محمود");
        Guid[] expected = [hamzaAbove.Id, hamzaBelow.Id, bare.Id, vowelled.Id];

        foreach (var spelling in new[] { "أحمد", "احمد", "إحمد", "آحمد" })
        {
            var term = SearchTextNormalizer.Normalize(spelling);
            await using var scope = services.Scope();
            var found = await scope.Context.Products.AsNoTracking()
                .Where(product => EF.Functions.Like(product.SearchName, "%" + term + "%"))
                .Select(product => product.Id)
                .ToListAsync(Ct);
            found.ShouldBe(expected, ignoreOrder: true, spelling);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT name || '|' || search_name FROM pos.products WHERE id = @id", new { id = vowelled.Id }))
            .ShouldBe("أَحْمَـد|احمد", "the name is stored exactly as entered; only search_name is normalized");
    }

    [Fact]
    public async Task Arabic_text_round_trips_in_names_search_names_and_jsonb()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddUserAsync("owner", SystemRoles.OwnerId, UiLanguages.Arabic);
        var category = await services.AddCategoryAsync("مشروبات ساخنة");
        var supplier = await services.AddSupplierAsync("شركة الأمل");
        var product = await services.AddProductAsync("قهوة عربية ١٢٠ غ", 4.5m);
        Customer customer;
        await using (var scope = services.Scope())
        {
            customer = Customer.Create("فاطمة الزهراء", "+961 1 234 567", null, "زبونة دائمة", services.Now());
            scope.Context.Customers.Add(customer);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using (var scope = services.Scope())
        {
            using var payload = JsonDocument.Parse("""{"note":"بدون سكر","lines":[{"name":"قهوة عربية"}]}""");
            (await scope.Drafts.UpsertAsync(new CheckoutDraft(CheckoutDraft.MainTerminal, Guid.CreateVersion7(), owner.Id, null,
                payload.RootElement.Clone(), 1, services.Now()), Ct)).ShouldBe(DraftSaveOutcome.Saved);
        }

        await using (var scope = services.Scope())
        {
            (await scope.Context.Categories.AsNoTracking().SingleAsync(row => row.Id == category.Id, Ct)).Name.ShouldBe("مشروبات ساخنة");
            var storedSupplier = await scope.Context.Suppliers.AsNoTracking().SingleAsync(row => row.Id == supplier.Id, Ct);
            storedSupplier.Name.ShouldBe("شركة الأمل");
            storedSupplier.SearchName.ShouldBe(SearchTextNormalizer.Normalize("شركة الأمل"));
            var storedProduct = (await scope.Products.GetAsync(product.Id, Ct)).ShouldNotBeNull();
            storedProduct.Name.ShouldBe("قهوة عربية ١٢٠ غ");
            storedProduct.SearchName.ShouldBe("قهوه عربيه ١٢٠ غ");
            var storedCustomer = await scope.Context.Customers.AsNoTracking().SingleAsync(row => row.Id == customer.Id, Ct);
            storedCustomer.Name.ShouldBe("فاطمة الزهراء");
            storedCustomer.Notes.ShouldBe("زبونة دائمة");
            storedCustomer.SearchName.ShouldBe("فاطمه الزهراء");
            var draft = (await scope.Drafts.GetAsync(Ct)).ShouldNotBeNull();
            draft.Payload.GetProperty("note").GetString().ShouldBe("بدون سكر");
            draft.Payload.GetProperty("lines")[0].GetProperty("name").GetString().ShouldBe("قهوة عربية");
            (await scope.Context.Users.AsNoTracking().SingleAsync(row => row.Id == owner.Id, Ct)).PreferredLanguage.ShouldBe("ar");
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT payload ->> 'note' FROM pos.checkout_drafts")).ShouldBe("بدون سكر");
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.customers WHERE search_name LIKE '%' || @term || '%'",
            new { term = SearchTextNormalizer.Normalize("فاطمة") })).ShouldBe(1);
        (await app.ScalarAsync<string>("SHOW server_encoding")).ShouldBe("UTF8");
    }

    [Fact]
    public async Task Preferred_language_is_en_ar_or_null()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        var owner = await services.AddOwnerAsync();
        await services.AddUserAsync("english", SystemRoles.CashierId, UiLanguages.English);
        await services.AddUserAsync("arabic", SystemRoles.CashierId, UiLanguages.Arabic);

        await using var app = await db.OpenAppAsync();
        (await app.ListAsync<string>("SELECT username || '=' || coalesce(preferred_language, '∅') FROM pos.users ORDER BY username"))
            .ShouldBe(["arabic=ar", "english=en", "owner=∅"]);

        const string insert = """
            INSERT INTO pos.users (id, username, display_name, password_hash, role_id, preferred_language, created_at, updated_at)
            VALUES (gen_random_uuid(), @username, 'X', 'hash', @role, @language, now(), now())
            """;
        foreach (var language in new[] { "fr", "AR", "En", "" })
        {
            await app.ShouldViolateCheckAsync(insert, "ck_users_preferred_language", new { username = "lang" + language.Length, role = SystemRoles.CashierId, language });
        }

        await app.ShouldViolateCheckAsync("UPDATE pos.users SET preferred_language = 'de' WHERE id = @id", "ck_users_preferred_language", new { id = owner.Id });
    }
}
