using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Partners;

namespace YourPOS.Infrastructure.Persistence.Configurations.Partners;

/// <summary><c>customers</c> (DATABASE.md §3.3): names are not unique; Arabic-aware search on <c>search_name</c> (U1).</summary>
internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(customer => customer.Id).HasName("pk_customers");
        builder.Property(customer => customer.Id).ValueGeneratedNever();
        builder.Property(customer => customer.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();

        builder.HasIndex(customer => customer.SearchName).HasDatabaseName("ix_customers_search_name_trgm")
            .HasMethod("gin").HasOperators("ext.gin_trgm_ops");
        builder.HasIndex(customer => customer.Phone).HasDatabaseName("ix_customers_phone");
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
