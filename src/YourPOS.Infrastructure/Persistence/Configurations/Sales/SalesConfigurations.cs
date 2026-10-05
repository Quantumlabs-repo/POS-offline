using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Cash;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Partners;
using YourPOS.Domain.Sales;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Sales;

/// <summary>
/// <c>sales</c> (DATABASE.md §3.4): a row exists only once completed, so there is no status column; insert-only.
/// The line-total formula depends on <c>prices_include_tax</c> and is a Domain rule, not a CHECK.
/// </summary>
internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales", table =>
        {
            table.HasCheckConstraint("ck_sales_amounts_nonneg",
                "subtotal >= 0 AND discount_total >= 0 AND tax_total >= 0 AND total >= 0");
            table.HasCheckConstraint("ck_sales_discount_le_subtotal", "discount_total <= subtotal");
            table.HasCheckConstraint("ck_sales_total_formula",
                "total = subtotal - discount_total + CASE WHEN prices_include_tax THEN 0 ELSE tax_total END");
        });
        builder.HasKey(sale => sale.Id).HasName("pk_sales");
        builder.Property(sale => sale.Id).ValueGeneratedNever();
        builder.Property(sale => sale.Number).HasColumnName("sale_number");

        builder.HasOne<CashSession>().WithMany().HasForeignKey(sale => sale.CashSessionId)
            .HasConstraintName("fk_sales_cash_sessions_cash_session_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(sale => sale.CashierUserId)
            .HasConstraintName("fk_sales_users_cashier_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(sale => sale.CustomerId)
            .HasConstraintName("fk_sales_customers_customer_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(sale => sale.Items).WithOne().HasForeignKey(item => item.SaleId)
            .HasConstraintName("fk_sale_items_sales_sale_id").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(sale => sale.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(sale => sale.Payments).WithOne().HasForeignKey(payment => payment.SaleId)
            .HasConstraintName("fk_payments_sales_sale_id").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(sale => sale.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(sale => sale.Number).IsUnique().HasDatabaseName("ux_sales_sale_number");
        builder.HasIndex(sale => sale.BusinessDate).HasDatabaseName("ix_sales_business_date");
        builder.HasIndex(sale => sale.CompletedAt).HasDatabaseName("ix_sales_completed_at");
        builder.HasIndex(sale => sale.CashSessionId).HasDatabaseName("ix_sales_cash_session_id");
        builder.HasIndex(sale => new { sale.CashierUserId, sale.BusinessDate }).HasDatabaseName("ix_sales_cashier_user_id_business_date");
        builder.HasIndex(sale => sale.CustomerId).HasFilter("customer_id IS NOT NULL").HasDatabaseName("ix_sales_customer_id");
    }
}

/// <summary><c>sale_items</c>: a snapshot of the product at sale time (DATABASE.md §3.4, U7).</summary>
internal sealed class SaleItemConfiguration : IEntityTypeConfiguration<SaleItem>
{
    public void Configure(EntityTypeBuilder<SaleItem> builder)
    {
        builder.ToTable("sale_items", table =>
        {
            table.HasCheckConstraint("ck_sale_items_line_number_positive", CheckSql.Positive("line_number"));
            table.HasCheckConstraint("ck_sale_items_sale_unit", CheckSql.InCodes<SaleUnit>("sale_unit"));
            table.HasCheckConstraint("ck_sale_items_quantity_positive", CheckSql.Positive("quantity"));
            table.HasCheckConstraint("ck_sale_items_unit_price_nonneg", CheckSql.NonNegative("unit_price"));
            table.HasCheckConstraint("ck_sale_items_line_subtotal_nonneg", CheckSql.NonNegative("line_subtotal"));
            table.HasCheckConstraint("ck_sale_items_discount_amount_nonneg", CheckSql.NonNegative("discount_amount"));
            table.HasCheckConstraint("ck_sale_items_discount_le_line_subtotal", "discount_amount <= line_subtotal");
            table.HasCheckConstraint("ck_sale_items_tax_rate_percent_range", CheckSql.PercentRange("tax_rate_percent"));
            table.HasCheckConstraint("ck_sale_items_tax_amount_nonneg", CheckSql.NonNegative("tax_amount"));
            table.HasCheckConstraint("ck_sale_items_line_total_nonneg", CheckSql.NonNegative("line_total"));
            table.HasCheckConstraint("ck_sale_items_unit_cost_nonneg", CheckSql.NonNegative("unit_cost"));
        });
        builder.HasKey(item => item.Id).HasName("pk_sale_items");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.DiscountAmount).HasSchemaDefault(Money.Zero);
        builder.Property(item => item.TaxRate).HasColumnName("tax_rate_percent");

        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId)
            .HasConstraintName("fk_sale_items_products_product_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.SaleId, item.LineNumber }).IsUnique().HasDatabaseName("ux_sale_items_sale_id_line_number");
        builder.HasIndex(item => item.ProductId).HasDatabaseName("ix_sale_items_product_id");
    }
}

/// <summary><c>payments</c> (DATABASE.md §3.4): amount applied (net of change); tender types CASH and CARD.</summary>
internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", table =>
        {
            table.HasCheckConstraint("ck_payments_method", CheckSql.InCodes<PaymentMethod>("method"));
            table.HasCheckConstraint("ck_payments_amount_positive", CheckSql.Positive("amount"));
            table.HasCheckConstraint("ck_payments_tendered_cash_only", "method = 'CASH' OR tendered_amount IS NULL");
            table.HasCheckConstraint("ck_payments_tendered_ge_amount", "tendered_amount IS NULL OR tendered_amount >= amount");
            table.HasCheckConstraint("ck_payments_reference_card_only", "method = 'CARD' OR reference IS NULL");
            table.HasCheckConstraint("ck_payments_reference_length", "char_length(reference) <= 20");
        });
        builder.HasKey(payment => payment.Id).HasName("pk_payments");
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.HasIndex(payment => payment.SaleId).HasDatabaseName("ix_payments_sale_id");
    }
}

/// <summary><c>checkout_drafts</c>: the crash-recovery cart (U4, U13; DATABASE.md §3.4). Not financial history.</summary>
internal sealed class CheckoutDraftConfiguration : IEntityTypeConfiguration<CheckoutDraftRecord>
{
    public void Configure(EntityTypeBuilder<CheckoutDraftRecord> builder)
    {
        builder.ToTable("checkout_drafts", table =>
        {
            table.HasCheckConstraint("ck_checkout_drafts_terminal_id", "terminal_id = 'main'");
            table.HasCheckConstraint("ck_checkout_drafts_payload_object", "jsonb_typeof(payload) = 'object'");
            table.HasCheckConstraint("ck_checkout_drafts_payload_version_positive", CheckSql.Positive("payload_version"));
        });
        builder.HasKey(draft => draft.TerminalId).HasName("pk_checkout_drafts");
        builder.Property(draft => draft.TerminalId).HasSchemaDefault("main");
        builder.Property(draft => draft.Payload).HasColumnType(ColumnTypes.Jsonb);

        builder.HasOne<User>().WithMany().HasForeignKey(draft => draft.UserId)
            .HasConstraintName("fk_checkout_drafts_users_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashSession>().WithMany().HasForeignKey(draft => draft.CashSessionId)
            .HasConstraintName("fk_checkout_drafts_cash_sessions_cash_session_id").OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(draft => draft.UserId).HasDatabaseName("ix_checkout_drafts_user_id");
        builder.HasIndex(draft => draft.CashSessionId).HasDatabaseName("ix_checkout_drafts_cash_session_id");
    }
}
