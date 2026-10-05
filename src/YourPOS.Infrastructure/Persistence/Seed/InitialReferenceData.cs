using System.Globalization;
using System.Text;
using YourPOS.Application.Authorization;
using YourPOS.Domain.Documents;
using YourPOS.Domain.Identity;
using static YourPOS.Application.Authorization.PermissionCodes;

namespace YourPOS.Infrastructure.Persistence.Seed;

/// <summary>
/// The reference data the initial migration seeds (DATABASE.md §6, §10, §11; SECURITY.md §7.2): the permission rows
/// (exactly <see cref="PermissionCatalog"/>), the three system roles with fixed ids, their default permission links, the
/// three document counters and the default business-settings sections.
/// <para>
/// Seeding is raw SQL in the migration (<c>INSERT … ON CONFLICT DO NOTHING</c>), not EF <c>HasData</c>: HasData would
/// make later model edits generate <c>UpdateData</c>/<c>DeleteData</c> that overwrite settings or role links a customer
/// changed (§10 forbids that), and seeding must be idempotent. WP4 embeds the output of <see cref="ToSql"/> as a literal
/// in the initial migration (a migration must not change when this class evolves); a unit test keeps this class equal
/// to the catalog, and the integration tests compare the migrated database with it.
/// </para>
/// </summary>
public static class InitialReferenceData
{
    /// <summary>created_at / updated_at of seeded rows (no DB defaults on business timestamps, DATABASE.md §2.3).</summary>
    public static readonly DateTimeOffset SeededAt = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Role-editor descriptions (English, technical; the UI shows localized text by code).</summary>
    public static IReadOnlyDictionary<string, string> PermissionDescriptions { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [SalesCreate] = "Ring up and complete sales",
        [SalesDiscountApply] = "Apply discounts up to the configured ceiling",
        [SalesDiscountOverride] = "Apply discounts above the configured ceiling",
        [SalesReceiptReprint] = "Reprint a sale receipt",
        [SalesView] = "View sales",
        [SalesDraftVoid] = "Void another user's unfinished checkout draft",
        [ReturnsCreate] = "Process returns and refunds",
        [ReturnsView] = "View returns",
        [ProductsView] = "View products",
        [ProductsManage] = "Create and edit products, prices and barcodes",
        [CategoriesManage] = "Manage product categories",
        [InventoryView] = "View stock levels",
        [InventoryAdjust] = "Adjust stock and record damage",
        [InventoryCostCorrect] = "Correct a product's average cost",
        [InventoryReconcile] = "Rebuild the stock cache from the stock ledger",
        [SuppliersManage] = "Manage suppliers",
        [PurchasesCreate] = "Receive purchases",
        [PurchasesView] = "View purchases",
        [CustomersView] = "View customers",
        [CustomersManage] = "Create and edit customers",
        [ExpensesCreate] = "Record expenses",
        [ExpensesView] = "View expenses",
        [ExpensesVoid] = "Void a recorded expense",
        [ExpensesCategoriesManage] = "Manage expense categories",
        [CashSessionOpen] = "Open a cash session",
        [CashSessionClose] = "Close a cash session",
        [CashMovementCreate] = "Record cash in and cash out",
        [CashDrawerOpen] = "Open the cash drawer manually",
        [CashSessionView] = "View cash sessions",
        [ReportsView] = "View reports",
        [ReportsProfitView] = "View cost and profit figures",
        [DashboardView] = "View the dashboard",
        [UsersManage] = "Manage user accounts",
        [RolesManage] = "Edit role permissions",
        [SettingsManage] = "Change business settings",
        [SettingsDeviceManage] = "Change this computer's device and backup settings",
        [AuditView] = "View the audit log",
        [BackupCreate] = "Create and validate backups",
        [BackupRestore] = "Restore a backup",
        [LicenseView] = "View license information",
        [LicenseManage] = "Install and renew the license",
        [DataExport] = "Export business data",
    };

    public static IReadOnlyList<SystemRoleSeed> Roles { get; } =
    [
        new(SystemRoles.OwnerId, SystemRoles.OwnerName, SystemRole.Owner),
        new(SystemRoles.ManagerId, SystemRoles.ManagerName, SystemRole.Manager),
        new(SystemRoles.CashierId, SystemRoles.CashierName, SystemRole.Cashier),
    ];

    /// <summary>One row per kind: <c>('SALE','S',1)</c>, <c>('RETURN','R',1)</c>, <c>('PURCHASE','P',1)</c> (U2).</summary>
    public static IReadOnlyList<(DocumentKind Kind, string Prefix, long NextNumber)> DocumentCounters { get; } =
    [
        (DocumentKind.Sale, DocumentNumber.PrefixOf(DocumentKind.Sale).ToString(), 1),
        (DocumentKind.Return, DocumentNumber.PrefixOf(DocumentKind.Return).ToString(), 1),
        (DocumentKind.Purchase, DocumentNumber.PrefixOf(DocumentKind.Purchase).ToString(), 1),
    ];

    /// <summary>
    /// Default business-settings sections (DATABASE.md §11), schema version 1, <c>updated_by_user_id</c> NULL. Neutral,
    /// market-independent defaults (CLAUDE.md §26: nothing Lebanon-specific): the first-run wizard sets the store name,
    /// time zone and currency; tax starts disabled at 0 %.
    /// </summary>
    public static IReadOnlyList<(string Key, string Json)> DefaultSettings { get; } =
    [
        ("store", """{"name":"","address":"","phone":"","timeZone":"UTC","defaultUiLanguage":"en"}"""),
        ("currency", """{"code":"USD","symbol":"$","symbolPosition":"prefix","minorUnits":2,"decimalSeparator":".","groupSeparator":",","cashDenominations":[1,5,10,20,50,100]}"""),
        ("tax", """{"enabled":false,"pricesIncludeTax":true,"defaultRatePercent":0}"""),
        ("receipt", """{"footer":"","showCashier":true,"language":"en"}"""),
        ("inventory", """{"allowNegativeStock":true,"defaultMinStock":5}"""),
        ("sales", """{"maxDiscountPercentWithoutOverride":10}"""),
        ("security", """{"idleLockMinutes":10}"""),
    ];

    /// <summary>The permission codes granted to <paramref name="role"/> (Owner: every permission).</summary>
    public static IReadOnlyList<string> PermissionsOf(SystemRole role)
        => [.. PermissionCatalog.All.Where(definition => role == SystemRole.Owner || definition.DefaultRoles.Contains(role))
            .Select(definition => definition.Code)];

    /// <summary>
    /// Idempotent seed SQL (<c>ON CONFLICT DO NOTHING</c> everywhere, so customer changes are never overwritten). Literal
    /// values only; every value is a constant of this class or the permission catalog.
    /// </summary>
    public static string ToSql()
    {
        var at = Literal(SeededAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'+00'", CultureInfo.InvariantCulture));
        var sql = new StringBuilder();

        sql.AppendLine("INSERT INTO pos.permissions (code, description) VALUES");
        sql.AppendLine(string.Join(",\n", PermissionCatalog.All.Select(definition =>
            $"    ({Literal(definition.Code)}, {Literal(PermissionDescriptions[definition.Code])})")));
        sql.AppendLine("ON CONFLICT (code) DO NOTHING;");
        sql.AppendLine();

        sql.AppendLine("INSERT INTO pos.roles (id, name, is_system, created_at, updated_at) VALUES");
        sql.AppendLine(string.Join(",\n", Roles.Select(role =>
            $"    ({Literal(role.Id.ToString())}::uuid, {Literal(role.Name)}, TRUE, {at}::timestamptz, {at}::timestamptz)")));
        sql.AppendLine("ON CONFLICT (id) DO NOTHING;");
        sql.AppendLine();

        sql.AppendLine("INSERT INTO pos.role_permissions (role_id, permission_code) VALUES");
        sql.AppendLine(string.Join(",\n", Roles.SelectMany(role => PermissionsOf(role.Role).Select(code =>
            $"    ({Literal(role.Id.ToString())}::uuid, {Literal(code)})"))));
        sql.AppendLine("ON CONFLICT (role_id, permission_code) DO NOTHING;");
        sql.AppendLine();

        sql.AppendLine("INSERT INTO pos.document_counters (document_type, prefix, next_number) VALUES");
        sql.AppendLine(string.Join(",\n", DocumentCounters.Select(counter =>
            $"    ({Literal(Domain.Common.EnumCode.ToCode(counter.Kind))}, {Literal(counter.Prefix)}, {counter.NextNumber.ToString(CultureInfo.InvariantCulture)})")));
        sql.AppendLine("ON CONFLICT (document_type) DO NOTHING;");
        sql.AppendLine();

        sql.AppendLine("INSERT INTO pos.application_settings (key, value, schema_version, updated_at, updated_by_user_id) VALUES");
        sql.AppendLine(string.Join(",\n", DefaultSettings.Select(setting =>
            $"    ({Literal(setting.Key)}, {Literal(setting.Json)}::jsonb, 1, {at}::timestamptz, NULL)")));
        sql.AppendLine("ON CONFLICT (key) DO NOTHING;");
        return sql.ToString();
    }

    private static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}

/// <summary>A seeded system role (fixed id, DATABASE.md §2.2).</summary>
public sealed record SystemRoleSeed(Guid Id, string Name, SystemRole Role);
