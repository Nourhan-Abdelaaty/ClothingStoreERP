using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.ToTable("ProductVariants", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                CatalogModelConstants.SellingPriceNonNegativeCheckConstraint,
                "[SellingPrice] >= 0");
            tableBuilder.HasCheckConstraint(
                CatalogModelConstants.DefaultPurchasePriceNonNegativeCheckConstraint,
                "[DefaultPurchasePrice] IS NULL OR [DefaultPurchasePrice] >= 0");
        });

        builder.HasKey(variant => variant.Id);
        builder.Property(variant => variant.Id).ValueGeneratedNever();

        builder.Property(variant => variant.Sku)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property<string>(CatalogModelConstants.NormalizedSkuColumn)
            .UseCollation(CatalogModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(200)
            .IsRequired();

        builder.HasIndex(CatalogModelConstants.NormalizedSkuColumn)
            .IsUnique()
            .HasDatabaseName(CatalogModelConstants.VariantSkuUniqueIndex);

        builder.Property(variant => variant.SellingPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(variant => variant.DefaultPurchasePrice)
            .HasPrecision(18, 2)
            .IsRequired(false);

        builder.Property(variant => variant.ImagePath)
            .IsRequired(false)
            .HasMaxLength(ProductVariant.ImagePathMaxLength);

        builder.Property(variant => variant.Barcode)
            .IsRequired(false)
            .HasMaxLength(200);

        builder.HasIndex(variant => variant.Barcode)
            .IsUnique()
            .HasFilter("[Barcode] IS NOT NULL")
            .HasDatabaseName(CatalogModelConstants.VariantBarcodeUniqueIndex);

        builder.Property(variant => variant.Size)
            .IsRequired(false)
            .HasMaxLength(100);

        builder.Property(variant => variant.Color)
            .IsRequired(false)
            .HasMaxLength(100);

        builder.Property(variant => variant.IsActive)
            .IsRequired();

        builder.HasOne(variant => variant.Product)
            .WithMany(product => product.Variants)
            .HasForeignKey(CatalogModelConstants.ProductIdColumn)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
