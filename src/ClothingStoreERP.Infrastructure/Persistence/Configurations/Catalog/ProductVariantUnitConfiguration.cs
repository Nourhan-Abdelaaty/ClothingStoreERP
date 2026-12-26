using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class ProductVariantUnitConfiguration : IEntityTypeConfiguration<ProductVariantUnit>
{
    public void Configure(EntityTypeBuilder<ProductVariantUnit> builder)
    {
        builder.ToTable(CatalogModelConstants.ProductVariantUnitsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                CatalogModelConstants.ProductVariantUnitConversionFactorCheckConstraint,
                "[ConversionFactor] > 0");
            tableBuilder.HasCheckConstraint(
                CatalogModelConstants.ProductVariantUnitSellingPriceCheckConstraint,
                "[SellingPrice] >= 0");
            tableBuilder.HasCheckConstraint(
                CatalogModelConstants.ProductVariantUnitBaseFactorCheckConstraint,
                "[IsBaseUnit] = 0 OR [ConversionFactor] = 1");
        });

        builder.HasKey(unit => unit.Id);
        builder.Property(unit => unit.Id).ValueGeneratedNever();

        builder.Property(unit => unit.ProductVariantId).IsRequired();
        builder.Property(unit => unit.UnitOfMeasureId).IsRequired();

        builder.Property(unit => unit.ConversionFactor)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(unit => unit.SellingPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(unit => unit.Barcode)
            .IsRequired(false)
            .HasMaxLength(ProductVariantUnit.BarcodeMaxLength);

        builder.HasIndex(unit => unit.Barcode)
            .IsUnique()
            .HasFilter("[Barcode] IS NOT NULL")
            .HasDatabaseName(CatalogModelConstants.ProductVariantUnitBarcodeUniqueIndex);

        builder.HasIndex(unit => new { unit.ProductVariantId, unit.UnitOfMeasureId })
            .IsUnique()
            .HasDatabaseName(CatalogModelConstants.ProductVariantUnitUniqueIndex);

        builder.Property(unit => unit.IsBaseUnit).IsRequired();
        builder.Property(unit => unit.IsDefaultSalesUnit).IsRequired();
        builder.Property(unit => unit.IsDefaultPurchaseUnit).IsRequired();
        builder.Property(unit => unit.IsActive).IsRequired();

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(unit => unit.ProductVariantId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UnitOfMeasure>()
            .WithMany()
            .HasForeignKey(unit => unit.UnitOfMeasureId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
