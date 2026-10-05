using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;
using YourPOS.Domain.Identity;
using YourPOS.Domain.Inventory;
using YourPOS.Domain.Purchasing;
using YourPOS.Domain.Returns;
using YourPOS.Domain.Sales;

namespace YourPOS.Infrastructure.Persistence.Configurations.Inventory;

/// <summary>
/// <c>inventory_items</c>, the maintained stock cache (DATABASE.md §3.2, §7): shared-key 1:1 with products, no
/// <c>quantity_on_hand &gt;= 0</c> CHECK (negative stock is configurable, D3).
/// </summary>
internal sealed class InventoryItemConfiguration : IEntityTypeConfiguration<InventoryItem>
{
    public void Configure(EntityTypeBuilder<InventoryItem> builder)
    {
        builder.ToTable("inventory_items");
        builder.HasKey(item => item.ProductId).HasName("pk_inventory_items");
        builder.Property(item => item.ProductId).ValueGeneratedNever();
        builder.Property(item => item.QuantityOnHand).HasSchemaDefault(Quantity.Zero);
        builder.HasRowVersion();

        builder.HasOne<Product>().WithOne().HasForeignKey<InventoryItem>(item => item.ProductId)
            .HasConstraintName("fk_inventory_items_products_product_id").OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary><c>stock_movements</c>, the authoritative append-only ledger (DATABASE.md §3.2, R13).</summary>
internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("stock_movements", table =>
        {
            table.HasCheckConstraint("ck_stock_movements_movement_type", CheckSql.InCodes<StockMovementType>("movement_type"));
            table.HasCheckConstraint("ck_stock_movements_quantity_change_nonzero", "quantity_change <> 0");
            table.HasCheckConstraint("ck_stock_movements_unit_cost_nonneg", CheckSql.NonNegative("unit_cost"));
            table.HasCheckConstraint("ck_stock_movements_sign",
                "(movement_type IN ('SALE', 'DAMAGE') AND quantity_change < 0)"
                + " OR (movement_type IN ('PURCHASE', 'RETURN', 'INITIAL_STOCK') AND quantity_change > 0)"
                + " OR (movement_type = 'ADJUSTMENT' AND quantity_change <> 0)");
            table.HasCheckConstraint("ck_stock_movements_source",
                "(movement_type = 'SALE' AND sale_item_id IS NOT NULL AND purchase_item_id IS NULL AND return_item_id IS NULL)"
                + " OR (movement_type = 'PURCHASE' AND purchase_item_id IS NOT NULL AND sale_item_id IS NULL AND return_item_id IS NULL)"
                + " OR (movement_type = 'RETURN' AND return_item_id IS NOT NULL AND sale_item_id IS NULL AND purchase_item_id IS NULL)"
                + " OR (movement_type IN ('ADJUSTMENT', 'DAMAGE', 'INITIAL_STOCK') AND sale_item_id IS NULL AND purchase_item_id IS NULL AND return_item_id IS NULL)");
            table.HasCheckConstraint("ck_stock_movements_reason",
                "movement_type NOT IN ('ADJUSTMENT', 'DAMAGE') OR (reason IS NOT NULL AND btrim(reason) <> '')");
        });
        builder.HasKey(movement => movement.Id).HasName("pk_stock_movements");
        builder.Property(movement => movement.Id).ValueGeneratedNever();

        // GENERATED ALWAYS AS IDENTITY: strict insertion order; never written by the application.
        builder.Property(movement => movement.Seq).UseIdentityAlwaysColumn();
        builder.Property(movement => movement.Seq).Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(movement => movement.Seq).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.HasIndex(movement => movement.Seq).IsUnique().HasDatabaseName("ux_stock_movements_seq");

        builder.HasOne<Product>().WithMany().HasForeignKey(movement => movement.ProductId)
            .HasConstraintName("fk_stock_movements_products_product_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleItem>().WithMany().HasForeignKey(movement => movement.SaleItemId)
            .HasConstraintName("fk_stock_movements_sale_items_sale_item_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseItem>().WithMany().HasForeignKey(movement => movement.PurchaseItemId)
            .HasConstraintName("fk_stock_movements_purchase_items_purchase_item_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReturnItem>().WithMany().HasForeignKey(movement => movement.ReturnItemId)
            .HasConstraintName("fk_stock_movements_return_items_return_item_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(movement => movement.UserId)
            .HasConstraintName("fk_stock_movements_users_user_id").OnDelete(DeleteBehavior.Restrict);

        // One movement per source line (prevents double posting); these also serve as the FK indexes.
        builder.HasIndex(movement => movement.SaleItemId).IsUnique().HasFilter("sale_item_id IS NOT NULL")
            .HasDatabaseName("ux_stock_movements_sale_item_id");
        builder.HasIndex(movement => movement.PurchaseItemId).IsUnique().HasFilter("purchase_item_id IS NOT NULL")
            .HasDatabaseName("ux_stock_movements_purchase_item_id");
        builder.HasIndex(movement => movement.ReturnItemId).IsUnique().HasFilter("return_item_id IS NOT NULL")
            .HasDatabaseName("ux_stock_movements_return_item_id");

        builder.HasIndex(movement => new { movement.ProductId, movement.Seq }).IsDescending(false, true)
            .HasDatabaseName("ix_stock_movements_product_id_seq");
        builder.HasIndex(movement => movement.OccurredAt).HasDatabaseName("ix_stock_movements_occurred_at");
        builder.HasIndex(movement => movement.UserId).HasDatabaseName("ix_stock_movements_user_id");
    }
}
