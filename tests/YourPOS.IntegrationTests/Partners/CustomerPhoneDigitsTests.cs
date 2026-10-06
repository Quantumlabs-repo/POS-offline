using Microsoft.EntityFrameworkCore;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Search;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Partners;

/// <summary>
/// Owner ruling D17: <c>customers.phone_digits</c> holds the ASCII digits of the entered phone for an indexed prefix
/// search; <c>phone</c> keeps the number exactly as entered. (The Phase 9 customer search service is not built yet.)
/// </summary>
public sealed class CustomerPhoneDigitsTests(PostgresFixture postgres)
{
    private const string InsertCustomer = """
        INSERT INTO pos.customers (id, name, search_name, phone, phone_digits, email, notes, is_active, created_at, updated_at)
        VALUES (gen_random_uuid(), 'Raw', 'raw', @phone::text, @digits::text, NULL, NULL, true, now(), now())
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Arabic_indic_entry_is_stored_as_entered_with_ascii_digits()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        const string entered = "٠٣ / ١٢٣-٤٥٦";
        Customer customer;
        await using (var scope = services.Scope())
        {
            customer = Customer.Create("سارة", entered, null, null, services.Now());
            scope.Context.Customers.Add(customer);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using (var scope = services.Scope())
        {
            var stored = await scope.Context.Customers.AsNoTracking().SingleAsync(row => row.Id == customer.Id, Ct);
            stored.Phone.ShouldBe(entered);
            stored.PhoneDigits.ShouldBe("03123456");
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT phone || '|' || phone_digits FROM pos.customers WHERE id = @id", new { id = customer.Id }))
            .ShouldBe(entered + "|03123456");
    }

    [Fact]
    public async Task Updating_the_contact_recomputes_or_clears_the_digits()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        var services = db.CreateServices();
        Customer customer;
        await using (var scope = services.Scope())
        {
            customer = Customer.Create("Rami", "03 123 456", null, null, services.Now());
            scope.Context.Customers.Add(customer);
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using (var scope = services.Scope())
        {
            var tracked = await scope.Context.Customers.SingleAsync(row => row.Id == customer.Id, Ct);
            tracked.UpdateContact("+961 ۷۱ 000 111", null, null, services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using var app = await db.OpenAppAsync();
        (await app.ScalarAsync<string>("SELECT phone_digits FROM pos.customers WHERE id = @id", new { id = customer.Id })).ShouldBe("96171000111");

        await using (var scope = services.Scope())
        {
            var tracked = await scope.Context.Customers.SingleAsync(row => row.Id == customer.Id, Ct);
            tracked.UpdateContact(null, null, null, services.Now());
            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.customers WHERE id = @id AND phone IS NULL AND phone_digits IS NULL",
            new { id = customer.Id })).ShouldBe(1);
    }

    [Fact]
    public async Task Checks_reject_non_digit_values_and_digits_without_a_phone()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ExecAsync(InsertCustomer, new { phone = "03-123", digits = "03123" })).ShouldBe(1);
        (await app.ExecAsync(InsertCustomer, new { phone = "ask at counter", digits = DBNull.Value })).ShouldBe(1);
        (await app.ExecAsync(InsertCustomer, new { phone = DBNull.Value, digits = DBNull.Value })).ShouldBe(1);

        await app.ShouldViolateCheckAsync(InsertCustomer, "ck_customers_phone_digits_format", new { phone = "03-123", digits = "03-123" });
        await app.ShouldViolateCheckAsync(InsertCustomer, "ck_customers_phone_digits_format", new { phone = "+961", digits = "+961" });
        await app.ShouldViolateCheckAsync(InsertCustomer, "ck_customers_phone_digits_format", new { phone = "٠٣", digits = "٠٣" });
        await app.ShouldViolateCheckAsync(InsertCustomer, "ck_customers_phone_digits_format", new { phone = "x", digits = "" });
        await app.ShouldViolateCheckAsync(InsertCustomer, "ck_customers_phone_digits_requires_phone", new { phone = DBNull.Value, digits = "03123" });
    }

    [Fact]
    public async Task A_prefix_search_on_the_digits_uses_the_index_and_matches_every_entry_format()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("""
                INSERT INTO pos.customers (id, name, search_name, phone, phone_digits, is_active, created_at, updated_at)
                SELECT gen_random_uuid(), 'C' || g, 'c' || g, '7' || lpad(g::text, 7, '0'), '7' || lpad(g::text, 7, '0'), true, now(), now()
                FROM generate_series(1, 5000) AS g;
                """);
        }

        var services = db.CreateServices();
        await using (var scope = services.Scope())
        {
            foreach (var phone in new[] { "03 123 456", "٠٣١٢٣٤٥٧", "(03) 12-77", "+961 3 123 456" })
            {
                scope.Context.Customers.Add(Customer.Create("Match " + phone, phone, null, null, services.Now()));
            }

            await scope.UnitOfWork.SaveChangesAsync(Ct);
        }

        await using (var owner = await db.OpenOwnerAsync())
        {
            await owner.ExecAsync("ANALYZE pos.customers");
        }

        var pattern = PhoneDigitsNormalizer.Normalize("٠٣-١٢") + "%";
        pattern.ShouldBe("0312%");
        await using var app = await db.OpenAppAsync();
        await using var transaction = await app.BeginTransactionAsync(Ct);
        await app.ExecAsync("SET LOCAL enable_seqscan = off");
        var plan = string.Join('\n', await app.ListAsync<string>(
            "EXPLAIN SELECT id FROM pos.customers WHERE phone_digits LIKE @pattern", new { pattern }));
        plan.ShouldContain("ix_customers_phone_digits", Case.Sensitive, plan);

        (await app.ListAsync<string>("SELECT phone FROM pos.customers WHERE phone_digits LIKE @pattern ORDER BY phone_digits", new { pattern }))
            .ShouldBe(["03 123 456", "٠٣١٢٣٤٥٧", "(03) 12-77"]);
        await transaction.RollbackAsync(Ct);
    }
}
