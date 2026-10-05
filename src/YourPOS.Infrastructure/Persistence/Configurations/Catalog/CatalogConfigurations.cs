using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Catalog;
using YourPOS.Domain.Common;

namespace YourPOS.Infrastructure.Persistence.Configurations.Catalog;

/// <summary><c>categories</c> (DATABASE.md §3.1). <c>ux_categories_name_ci</c> on <c>lower(name)</c> is added by the migration.</summary>
internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", table =>
            table.HasCheckConstraint("ck_categories_name_length", "char_length(btrim(name)) BETWEEN 1 AND 100"));
        builder.HasKey(category => category.Id).HasName("pk_categories");
        builder.Property(category => category.Id).ValueGeneratedNever();
        builder.Property(category => category.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();
    }
}

/// <summary>
/// <c>products</c> (DATABASE.md §3.1, U1, U7). <c>ux_products_sku_ci</c> on <c>lower(sku)</c> is added by the migration.
/// Barcodes are part of the aggregate; removing one from <see cref="Product.Barcodes"/> deletes its row.
/// </summary>
internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", table =>
        {
            table.HasCheckConstraint("ck_products_sale_unit", CheckSql.InCodes<SaleUnit>("sale_unit"));
            table.HasCheckConstraint("ck_products_sale_price_nonneg", CheckSql.NonNegative("sale_price"));
            table.HasCheckConstraint("ck_products_average_cost_nonneg", CheckSql.NonNegative("average_cost"));
            table.HasCheckConstraint("ck_products_tax_rate_percent_range", CheckSql.PercentRange("tax_rate_percent"));
            table.HasCheckConstraint("ck_products_min_stock_nonneg", CheckSql.NonNegative("min_stock"));
            table.HasCheckConstraint("ck_products_sku_length", "char_length(sku) BETWEEN 1 AND 64");
        });
        builder.HasKey(product => product.Id).HasName("pk_products");
        builder.Property(product => product.Id).ValueGeneratedNever();
        builder.Property(product => product.SaleUnit).HasSchemaDefault(SaleUnit.Each);
        builder.Property(product => product.AverageCost).HasSchemaDefault(Money.Zero);
        builder.Property(product => product.TaxRate).HasColumnName("tax_rate_percent").HasSchemaDefault(Percentage.Zero);
        builder.Property(product => product.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();

        builder.HasOne<Category>().WithMany().HasForeignKey(product => product.CategoryId)
            .HasConstraintName("fk_products_categories_category_id").OnDelete(DeleteBehavior.Restrict);

        // ClientCascade (database: NO ACTION unless the migration states RESTRICT) lets EF delete a barcode row that the
        // aggregate removed; products are never deleted (no DELETE privilege), so the database action never fires.
        builder.HasMany(product => product.Barcodes).WithOne().HasForeignKey(barcode => barcode.ProductId)
            .HasConstraintName("fk_barcodes_products_product_id").OnDelete(DeleteBehavior.ClientCascade);
        builder.Navigation(product => product.Barcodes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(product => product.CategoryId).HasDatabaseName("ix_products_category_id");
        builder.HasIndex(product => product.SearchName).HasDatabaseName("ix_products_search_name_trgm")
            .HasMethod("gin").HasOperators("ext.gin_trgm_ops");
        builder.HasIndex(product => product.Sku).HasDatabaseName("ix_products_sku_trgm")
            .HasMethod("gin").HasOperators("ext.gin_trgm_ops");
    }
}

/// <summary>
/// <c>barcodes</c> (DATABASE.md §3.1): the checkout scan path is one equality lookup on <c>ux_barcodes_code</c>. The
/// format check also rejects control characters (a scanner suffix such as CR or TAB that leaked into the value, review
/// A5); btrim only strips spaces. The Domain accepts printable ASCII only, so this is a backstop, not the rule.
/// </summary>
internal sealed class BarcodeConfiguration : IEntityTypeConfiguration<Barcode>
{
    public void Configure(EntityTypeBuilder<Barcode> builder)
    {
        builder.ToTable("barcodes", table =>
            table.HasCheckConstraint("ck_barcodes_code_format", "char_length(code) BETWEEN 1 AND 64 AND code = btrim(code) AND code !~ '[[:cntrl:]]'"));
        builder.HasKey(barcode => barcode.Id).HasName("pk_barcodes");
        builder.Property(barcode => barcode.Id).ValueGeneratedNever();
        builder.Property(barcode => barcode.Code).HasColumnName("code");
        builder.HasIndex(barcode => barcode.Code).IsUnique().HasDatabaseName("ux_barcodes_code");
        builder.HasIndex(barcode => barcode.ProductId).HasDatabaseName("ix_barcodes_product_id");
    }
}
