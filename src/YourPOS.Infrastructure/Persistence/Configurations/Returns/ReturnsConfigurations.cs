using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;

namespace YourPOS.Infrastructure.Persistence.Configurations.Returns;

/// <summary><c>returns</c> (DATABASE.md §3.6): always references the original sale (D16, U3); insert-only.</summary>
internal sealed class ReturnConfiguration : IEntityTypeConfiguration<Return>
{
    public void Configure(EntityTypeBuilder<Return> builder)
    {
        builder.ToTable("returns", table =>
        {
            table.HasCheckConstraint("ck_returns_refund_method", CheckSql.InCodes<RefundMethod>("refund_method"));
            table.HasCheckConstraint("ck_returns_refund_total_nonneg", CheckSql.NonNegative("refund_total"));
            table.HasCheckConstraint("ck_returns_tax_total_nonneg", CheckSql.NonNegative("tax_total"));
        });
        builder.HasKey(@return => @return.Id).HasName("pk_returns");
        builder.Property(@return => @return.Id).ValueGeneratedNever();
        builder.Property(@return => @return.Number).HasColumnName("return_number");

        builder.HasOne<Sale>().WithMany().HasForeignKey(@return => @return.SaleId)
            .HasConstraintName("fk_returns_sales_sale_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashSession>().WithMany().HasForeignKey(@return => @return.CashSessionId)
            .HasConstraintName("fk_returns_cash_sessions_cash_session_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(@return => @return.ProcessedByUserId)
            .HasConstraintName("fk_returns_users_processed_by_user_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(@return => @return.Items).WithOne().HasForeignKey(item => item.ReturnId)
            .HasConstraintName("fk_return_items_returns_return_id").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(@return => @return.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(@return => @return.Number).IsUnique().HasDatabaseName("ux_returns_return_number");
        builder.HasIndex(@return => @return.SaleId).HasDatabaseName("ix_returns_sale_id");
        builder.HasIndex(@return => @return.BusinessDate).HasDatabaseName("ix_returns_business_date");
        builder.HasIndex(@return => @return.CashSessionId).HasDatabaseName("ix_returns_cash_session_id");
        builder.HasIndex(@return => @return.ProcessedByUserId).HasDatabaseName("ix_returns_processed_by_user_id");
    }
}

/// <summary><c>return_items</c> (DATABASE.md §3.6).</summary>
internal sealed class ReturnItemConfiguration : IEntityTypeConfiguration<ReturnItem>
{
    public void Configure(EntityTypeBuilder<ReturnItem> builder)
    {
        builder.ToTable("return_items", table =>
        {
            table.HasCheckConstraint("ck_return_items_line_number_positive", CheckSql.Positive("line_number"));
            table.HasCheckConstraint("ck_return_items_quantity_positive", CheckSql.Positive("quantity"));
            table.HasCheckConstraint("ck_return_items_refund_amount_nonneg", CheckSql.NonNegative("refund_amount"));
            table.HasCheckConstraint("ck_return_items_tax_amount_nonneg", CheckSql.NonNegative("tax_amount"));
        });
        builder.HasKey(item => item.Id).HasName("pk_return_items");
        builder.Property(item => item.Id).ValueGeneratedNever();

        builder.HasOne<SaleItem>().WithMany().HasForeignKey(item => item.SaleItemId)
            .HasConstraintName("fk_return_items_sale_items_sale_item_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId)
            .HasConstraintName("fk_return_items_products_product_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.ReturnId, item.LineNumber }).IsUnique()
            .HasDatabaseName("ux_return_items_return_id_line_number");
        builder.HasIndex(item => item.SaleItemId).HasDatabaseName("ix_return_items_sale_item_id");
        builder.HasIndex(item => item.ProductId).HasDatabaseName("ix_return_items_product_id");
    }
}
