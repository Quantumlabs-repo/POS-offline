using System.Text.Json;
using YourPOS.Application.Authorization;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Seed;
using YourPOS.IntegrationTests.Fixtures;

namespace YourPOS.IntegrationTests.Schema;

/// <summary>The migration's reference data equals the catalogs (DATABASE.md §6, §10, §11; SECURITY.md §7.2).</summary>
public sealed class SeedDataTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Permissions_equal_the_permission_catalog()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ListAsync<string, string>("SELECT code, description FROM pos.permissions"))
            .ShouldBe(PermissionCatalog.All.Select(definition => (definition.Code, InitialReferenceData.PermissionDescriptions[definition.Code])), ignoreOrder: true);
    }

    [Fact]
    public async Task System_roles_have_fixed_ids_and_no_users_exist()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ListAsync<Guid, string>("SELECT id, name FROM pos.roles WHERE is_system"))
            .ShouldBe([(SystemRoles.OwnerId, "Owner"), (SystemRoles.ManagerId, "Manager"), (SystemRoles.CashierId, "Cashier")], ignoreOrder: true);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.roles")).ShouldBe(3);
        (await app.ScalarAsync<long>("SELECT count(*) FROM pos.users")).ShouldBe(0);
    }

    [Theory]
    [InlineData(SystemRole.Owner)]
    [InlineData(SystemRole.Manager)]
    [InlineData(SystemRole.Cashier)]
    public async Task Role_permissions_equal_the_security_matrix(SystemRole role)
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();
        var roleId = role switch
        {
            SystemRole.Owner => SystemRoles.OwnerId,
            SystemRole.Manager => SystemRoles.ManagerId,
            _ => SystemRoles.CashierId,
        };

        var expected = PermissionCatalog.All
            .Where(definition => role == SystemRole.Owner || definition.DefaultRoles.Contains(role))
            .Select(definition => definition.Code)
            .ToList();
        (await app.ListAsync<string>("SELECT permission_code FROM pos.role_permissions WHERE role_id = @roleId", new { roleId }))
            .ShouldBe(expected, ignoreOrder: true);

        if (role == SystemRole.Owner)
        {
            expected.Count.ShouldBe(PermissionCatalog.All.Count);
        }
    }

    [Fact]
    public async Task Document_counters_start_at_one()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        (await app.ListAsync<string, string>("SELECT document_type || ':' || next_number, prefix FROM pos.document_counters"))
            .ShouldBe([("SALE:1", "S"), ("RETURN:1", "R"), ("PURCHASE:1", "P")], ignoreOrder: true);
    }

    [Fact]
    public async Task Settings_sections_are_seeded_as_json_objects()
    {
        await using var db = await postgres.CreateDatabaseAsync();
        await using var app = await db.OpenAppAsync();

        var rows = await app.ListAsync<string, string>("SELECT key, value::text FROM pos.application_settings WHERE schema_version = 1 AND updated_by_user_id IS NULL");
        rows.Select(row => row.Item1).ShouldBe(["store", "currency", "tax", "receipt", "inventory", "sales", "security"], ignoreOrder: true);
        foreach (var (key, json) in rows)
        {
            using var actual = JsonDocument.Parse(json);
            using var expected = JsonDocument.Parse(InitialReferenceData.DefaultSettings.Single(setting => setting.Key == key).Json);
            JsonElement.DeepEquals(actual.RootElement, expected.RootElement).ShouldBeTrue(key);
        }

        (await app.ScalarAsync<bool>("SELECT (value->>'allowNegativeStock')::boolean FROM pos.application_settings WHERE key = 'inventory'")).ShouldBeTrue();
        (await app.ScalarAsync<string>("SELECT value->>'defaultUiLanguage' FROM pos.application_settings WHERE key = 'store'")).ShouldBe("en");
        (await app.ScalarAsync<string>("SELECT value->>'language' FROM pos.application_settings WHERE key = 'receipt'")).ShouldBe("en");
    }
}
