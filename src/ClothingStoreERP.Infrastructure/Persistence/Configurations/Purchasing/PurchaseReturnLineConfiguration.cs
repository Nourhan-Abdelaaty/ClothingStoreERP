using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class PurchaseReturnLineConfiguration : IEntityTypeConfiguration<PurchaseReturnLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReturnLine> builder)
    {
        builder.ToTable(PurchasingModelConstants.PurchaseReturnLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnLineQuantityPositiveCheckConstraint,
                "[ReturnQuantity] > 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnLineUnitPriceNonNegativeCheckConstraint,
                "[UnitPurchasePrice] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnLineAmountNonNegativeCheckConstraint,
                "[ReturnAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnLineGrossNonNegativeCheckConstraint,
                "[GrossReturnAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnLineDiscountNonNegativeCheckConstraint,
                "[ProratedDiscountAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                "CK_PurchaseReturnLines_ConversionFactor_Positive",
                "[ConversionFactorSnapshot] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_PurchaseReturnLines_BaseQuantity_Positive",
                "[BaseQuantity] > 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.PurchaseReturnId).IsRequired();
        builder.Property(line => line.PurchaseInvoiceLineId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SkuSnapshot)
            .IsRequired()
            .HasMaxLength(PurchaseReturnLine.SkuSnapshotMaxLength);

        builder.Property(line => line.ReturnQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.UnitOfMeasureId)
            .IsRequired(false);

        builder.Property(line => line.UnitNameSnapshot)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturnLine.UnitNameSnapshotMaxLength);

        builder.Property(line => line.ConversionFactorSnapshot)
            .HasPrecision(18, 3)
            .HasDefaultValue(1m)
            .IsRequired();

        builder.Property(line => line.BaseQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.UnitPurchasePrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(line => line.GrossReturnAmount)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(line => line.ProratedDiscountAmount)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(line => line.ReturnAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(line => line.Notes)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturnLine.NotesMaxLength);

        builder.HasIndex(line => new { line.PurchaseReturnId, line.PurchaseInvoiceLineId })
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.PurchaseReturnLineReturnInvoiceLineUniqueIndex);

        builder.HasOne<PurchaseReturn>()
            .WithMany(purchaseReturn => purchaseReturn.Lines)
            .HasForeignKey(line => line.PurchaseReturnId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseInvoiceLine>()
            .WithMany()
            .HasForeignKey(line => line.PurchaseInvoiceLineId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(line => line.ProductId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(line => line.ProductVariantId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
