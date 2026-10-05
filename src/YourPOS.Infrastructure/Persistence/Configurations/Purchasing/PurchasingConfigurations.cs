using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Purchasing;

namespace YourPOS.Infrastructure.Persistence.Configurations.Purchasing;

/// <summary>
/// <c>purchases</c>, recorded at receipt (DATABASE.md §3.5); insert-only. <c>ux_purchases_supplier_id_invoice_ref</c>
/// on <c>(supplier_id, lower(supplier_invoice_ref))</c> is added by the migration.
/// </summary>
internal sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable("purchases", table =>
            table.HasCheckConstraint("ck_purchases_total_cost_nonneg", CheckSql.NonNegative("total_cost")));
        builder.HasKey(purchase => purchase.Id).HasName("pk_purchases");
        builder.Property(purchase => purchase.Id).ValueGeneratedNever();
        builder.Property(purchase => purchase.Number).HasColumnName("purchase_number");

        builder.HasOne<Supplier>().WithMany().HasForeignKey(purchase => purchase.SupplierId)
            .HasConstraintName("fk_purchases_suppliers_supplier_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(purchase => purchase.ReceivedByUserId)
            .HasConstraintName("fk_purchases_users_received_by_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(purchase => purchase.Items).WithOne().HasForeignKey(item => item.PurchaseId)
            .HasConstraintName("fk_purchase_items_purchases_purchase_id").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(purchase => purchase.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(purchase => purchase.Number).IsUnique().HasDatabaseName("ux_purchases_purchase_number");
        builder.HasIndex(purchase => purchase.BusinessDate).HasDatabaseName("ix_purchases_business_date");
        builder.HasIndex(purchase => new { purchase.SupplierId, purchase.BusinessDate }).HasDatabaseName("ix_purchases_supplier_id_business_date");
        builder.HasIndex(purchase => purchase.ReceivedByUserId).HasDatabaseName("ix_purchases_received_by_user_id");
    }
}

/// <summary><c>purchase_items</c> (DATABASE.md §3.5): no product-name snapshot (internal view).</summary>
internal sealed class PurchaseItemConfiguration : IEntityTypeConfiguration<PurchaseItem>
{
    public void Configure(EntityTypeBuilder<PurchaseItem> builder)
    {
        builder.ToTable("purchase_items", table =>
        {
            table.HasCheckConstraint("ck_purchase_items_line_number_positive", CheckSql.Positive("line_number"));
            table.HasCheckConstraint("ck_purchase_items_quantity_positive", CheckSql.Positive("quantity"));
            table.HasCheckConstraint("ck_purchase_items_unit_cost_nonneg", CheckSql.NonNegative("unit_cost"));
            table.HasCheckConstraint("ck_purchase_items_line_total_nonneg", CheckSql.NonNegative("line_total"));
        });
        builder.HasKey(item => item.Id).HasName("pk_purchase_items");
        builder.Property(item => item.Id).ValueGeneratedNever();

        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId)
            .HasConstraintName("fk_purchase_items_products_product_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.PurchaseId, item.LineNumber }).IsUnique()
            .HasDatabaseName("ux_purchase_items_purchase_id_line_number");
        builder.HasIndex(item => item.ProductId).HasDatabaseName("ix_purchase_items_product_id");
    }
}
