using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Partners;

namespace YourPOS.Infrastructure.Persistence.Configurations.Partners;

/// <summary>
/// <c>customers</c> (DATABASE.md §3.3): names are not unique; Arabic-aware search on <c>search_name</c> (U1). Phone search uses
/// <c>phone_digits</c> (owner ruling D17): a <c>text_pattern_ops</c> btree serves prefix <c>LIKE '0312%'</c> independently of the
/// database collation, while <c>phone</c> keeps the number exactly as entered for display.
/// </summary>
internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", table =>
        {
            table.HasCheckConstraint("ck_customers_phone_digits_format", "phone_digits IS NULL OR phone_digits ~ '^[0-9]+$'");
            table.HasCheckConstraint("ck_customers_phone_digits_requires_phone", "phone_digits IS NULL OR phone IS NOT NULL");
        });
        builder.HasKey(customer => customer.Id).HasName("pk_customers");
        builder.Property(customer => customer.Id).ValueGeneratedNever();
        builder.Property(customer => customer.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();

        builder.HasIndex(customer => customer.SearchName).HasDatabaseName("ix_customers_search_name_trgm")
            .HasMethod("gin").HasOperators("ext.gin_trgm_ops");
        builder.HasIndex(customer => customer.PhoneDigits).HasDatabaseName("ix_customers_phone_digits")
            .HasOperators("text_pattern_ops");
    }
}

/// <summary><c>suppliers</c> (DATABASE.md §3.3). <c>ux_suppliers_name_ci</c> on <c>lower(name)</c> is added by the migration.</summary>
internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");
        builder.HasKey(supplier => supplier.Id).HasName("pk_suppliers");
        builder.Property(supplier => supplier.Id).ValueGeneratedNever();
        builder.Property(supplier => supplier.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();
    }
}
