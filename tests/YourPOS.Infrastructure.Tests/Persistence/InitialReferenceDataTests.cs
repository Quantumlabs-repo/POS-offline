using System.Text.Json;
using YourPOS.Application.Authorization;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Seed;

namespace YourPOS.Infrastructure.Tests.Persistence;

public sealed class InitialReferenceDataTests
{
    [Fact]
    public void Every_catalog_permission_has_a_description_and_nothing_else_is_seeded()
    {
        InitialReferenceData.PermissionDescriptions.Keys.Order(StringComparer.Ordinal)
            .ShouldBe(PermissionCatalog.All.Select(definition => definition.Code).Order(StringComparer.Ordinal));
        InitialReferenceData.PermissionDescriptions.Values.ShouldAllBe(description => !string.IsNullOrWhiteSpace(description));
        PermissionCatalog.All.ShouldAllBe(definition => Permission.IsValidCode(definition.Code));
    }

    [Fact]
    public void System_roles_use_the_fixed_ids_and_the_SECURITY_7_2_defaults()
    {
        InitialReferenceData.Roles.Select(role => role.Id).ShouldBe(SystemRoles.All);
        InitialReferenceData.PermissionsOf(SystemRole.Owner).Count.ShouldBe(PermissionCatalog.All.Count);
        InitialReferenceData.PermissionsOf(SystemRole.Manager).ShouldBe(PermissionCatalog.DefaultPermissionsFor(SystemRole.Manager), ignoreOrder: true);
        InitialReferenceData.PermissionsOf(SystemRole.Cashier).ShouldBe(PermissionCatalog.DefaultPermissionsFor(SystemRole.Cashier), ignoreOrder: true);
        InitialReferenceData.PermissionsOf(SystemRole.Cashier).ShouldNotContain(PermissionCodes.ReturnsCreate);
    }

    [Fact]
    public void Default_settings_are_json_objects_with_the_documented_values()
    {
        var sections = InitialReferenceData.DefaultSettings.ToDictionary(setting => setting.Key, setting => JsonDocument.Parse(setting.Json));
        try
        {
            sections.Keys.ShouldBe(["store", "currency", "tax", "receipt", "inventory", "sales", "security"], ignoreOrder: true);
            sections.Values.ShouldAllBe(document => document.RootElement.ValueKind == JsonValueKind.Object);
            sections["store"].RootElement.GetProperty("defaultUiLanguage").GetString().ShouldBe("en");
            sections["receipt"].RootElement.GetProperty("language").GetString().ShouldBe("en");
            sections["currency"].RootElement.GetProperty("code").GetString().ShouldBe("USD");
            sections["currency"].RootElement.GetProperty("minorUnits").GetInt32().ShouldBe(2);
            sections["inventory"].RootElement.GetProperty("allowNegativeStock").GetBoolean().ShouldBeTrue();
            sections["inventory"].RootElement.GetProperty("defaultMinStock").GetInt32().ShouldBe(5);
            sections["sales"].RootElement.GetProperty("maxDiscountPercentWithoutOverride").GetInt32().ShouldBe(10);
            sections["security"].RootElement.GetProperty("idleLockMinutes").GetInt32().ShouldBe(10);
        }
        finally
        {
            foreach (var document in sections.Values)
            {
                document.Dispose();
            }
        }
    }

    [Fact]
    public void Seed_sql_is_idempotent_and_covers_every_row()
    {
        var sql = InitialReferenceData.ToSql();

        sql.Split("ON CONFLICT").Length.ShouldBe(6);
        PermissionCatalog.All.ShouldAllBe(definition => sql.Contains($"'{definition.Code}'"));
        sql.ShouldContain("('SALE', 'S', 1)");
        sql.ShouldContain("('RETURN', 'R', 1)");
        sql.ShouldContain("('PURCHASE', 'P', 1)");
        sql.ShouldContain("'01920000-0000-7000-8000-000000000001'::uuid, 'Owner', TRUE");
        sql.ShouldNotContain("DELETE", Case.Sensitive);
        sql.ShouldNotContain("DO UPDATE", Case.Sensitive);
    }
}
