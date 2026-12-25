using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class PurchaseInvoiceLineConfiguration : IEntityTypeConfiguration<PurchaseInvoiceLine>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoiceLine> builder)
    {
        builder.ToTable(PurchasingModelConstants.PurchaseInvoiceLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineQuantityPositiveCheckConstraint,
                "[Quantity] > 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineAcceptedNonNegativeCheckConstraint,
                "[AcceptedQuantity] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineRejectedNonNegativeCheckConstraint,
                "[RejectedQuantity] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineBreakdownCheckConstraint,
                "[AcceptedQuantity] + [RejectedQuantity] = [Quantity]");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineUnitPriceNonNegativeCheckConstraint,
                "[UnitPurchasePrice] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceLineTotalNonNegativeCheckConstraint,
                "[LineTotal] >= 0");
            tableBuilder.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_ConversionFactor_Positive",
                "[ConversionFactorSnapshot] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_BaseQuantity_Positive",
                "[BaseQuantity] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_BaseAcceptedQuantity_NonNegative",
                "[BaseAcceptedQuantity] >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.PurchaseInvoiceId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SkuSnapshot)
            .IsRequired()
            .HasMaxLength(PurchaseInvoiceLine.SkuSnapshotMaxLength);

        builder.Property(line => line.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.AcceptedQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.RejectedQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.UnitOfMeasureId)
            .IsRequired(false);

        builder.Property(line => line.UnitNameSnapshot)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoiceLine.UnitNameSnapshotMaxLength);

        builder.Property(line => line.ConversionFactorSnapshot)
            .HasPrecision(18, 3)
            .HasDefaultValue(1m)
            .IsRequired();

        builder.Property(line => line.BaseQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.BaseAcceptedQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.UnitPurchasePrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(line => line.LineTotal)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(line => line.RejectionReason)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoiceLine.RejectionReasonMaxLength);

        builder.HasIndex(line => new { line.PurchaseInvoiceId, line.ProductVariantId })
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.PurchaseInvoiceLineInvoiceVariantUniqueIndex);

        builder.HasOne<PurchaseInvoice>()
            .WithMany(invoice => invoice.Lines)
            .HasForeignKey(line => line.PurchaseInvoiceId)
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
