using Microsoft.EntityFrameworkCore;
using YourPOS.Application.Abstractions.Audit;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Documents;
using YourPOS.Domain.Expenses;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Purchasing;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;
using YourPOS.Infrastructure.Persistence.Conversion;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context (ARCHITECTURE §5): schema <c>pos</c>, snake_case names, explicit DATABASE.md §2.1
/// constraint names (Fluent configurations per module under <c>Configurations/</c>). One instance per DI scope, i.e.
/// per dispatched command or query; never long-lived. Options come from <see cref="PosDbContextOptions"/>.
/// </summary>
public sealed class PosDbContext(DbContextOptions<PosDbContext> options) : DbContext(options)
{
    public const string Schema = "pos";

    /// <summary>Extensions live outside <c>pos</c> (R2, DATABASE.md §2.1).</summary>
    public const string ExtensionSchema = "ext";

    public const string TrigramExtension = "pg_trgm";

    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Barcode> Barcodes => Set<Barcode>();

    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Sale> Sales => Set<Sale>();

    public DbSet<SaleItem> SaleItems => Set<SaleItem>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<CheckoutDraftRecord> CheckoutDrafts => Set<CheckoutDraftRecord>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();

    public DbSet<Return> Returns => Set<Return>();

    public DbSet<ReturnItem> ReturnItems => Set<ReturnItem>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<User> Users => Set<User>();

    public DbSet<OwnerRecoveryRecord> OwnerRecovery => Set<OwnerRecoveryRecord>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();

    public DbSet<CashMovement> CashMovements => Set<CashMovement>();

    public DbSet<AuditLogRecord> AuditLogs => Set<AuditLogRecord>();

    public DbSet<ApplicationSettingRecord> ApplicationSettings => Set<ApplicationSettingRecord>();

    public DbSet<LicenseInformationRecord> LicenseInformation => Set<LicenseInformationRecord>();

    public DbSet<DocumentCounterRecord> DocumentCounters => Set<DocumentCounterRecord>();

    public DbSet<DocumentNumberRetirementRecord> DocumentNumberRetirements => Set<DocumentNumberRetirementRecord>();

    /// <summary>
    /// Type-wide mappings (DATABASE.md §2.3, §2.4): money <c>numeric(19,4)</c>, quantities <c>numeric(18,3)</c>,
    /// percentages <c>numeric(7,4)</c>, identifier value objects as text, every enum as its UPPER_SNAKE code.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<Money>().HaveConversion<MoneyConverter>().HaveColumnType(ColumnTypes.Money);
        configurationBuilder.Properties<Quantity>().HaveConversion<QuantityConverter>().HaveColumnType(ColumnTypes.Quantity);
        configurationBuilder.Properties<Percentage>().HaveConversion<PercentageConverter>().HaveColumnType(ColumnTypes.Percentage);
        configurationBuilder.Properties<Sku>().HaveConversion<SkuConverter>().HaveColumnType(ColumnTypes.Text);
        configurationBuilder.Properties<BarcodeValue>().HaveConversion<BarcodeValueConverter>().HaveColumnType(ColumnTypes.Text);
        configurationBuilder.Properties<Username>().HaveConversion<UsernameConverter, UsernameOrdinalComparer>().HaveColumnType(ColumnTypes.Text);

        MapEnum<SaleUnit>(configurationBuilder);
        MapEnum<StockMovementType>(configurationBuilder);
        MapEnum<PaymentMethod>(configurationBuilder);
        MapEnum<RefundMethod>(configurationBuilder);
        MapEnum<PaymentSource>(configurationBuilder);
        MapEnum<CashSessionStatus>(configurationBuilder);
        MapEnum<CashMovementType>(configurationBuilder);
        MapEnum<DocumentKind>(configurationBuilder);
        MapEnum<AuditOutcome>(configurationBuilder);
        MapEnum<DocumentNumberRetirementReason>(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasPostgresExtension(ExtensionSchema, TrigramExtension);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PosDbContext).Assembly, type => type.Namespace?.StartsWith(
            typeof(PosDbContext).Namespace + ".Configurations", StringComparison.Ordinal) == true);
    }

    private static void MapEnum<TEnum>(ModelConfigurationBuilder configurationBuilder)
        where TEnum : struct, Enum
        => configurationBuilder.Properties<TEnum>().HaveConversion<EnumCodeConverter<TEnum>>().HaveColumnType(ColumnTypes.Text);
}
