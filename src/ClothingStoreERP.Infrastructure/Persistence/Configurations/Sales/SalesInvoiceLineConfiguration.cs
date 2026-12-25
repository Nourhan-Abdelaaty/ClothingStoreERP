using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable(SalesModelConstants.SalesInvoiceLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceLineQuantityPositiveCheckConstraint,
                "[Quantity] > 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceLineUnitPriceNonNegativeCheckConstraint,
                "[UnitPrice] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceLineDiscountNonNegativeCheckConstraint,
                "[LineDiscountAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceLineDiscountWithinGrossCheckConstraint,
                "[LineDiscountAmount] <= [GrossLineTotal]");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceLineNetNonNegativeCheckConstraint,
                "[NetLineTotal] >= 0");
            tableBuilder.HasCheckConstraint(
                "CK_SalesInvoiceLines_CogsAmount_NonNegative",
                "[CogsAmount] IS NULL OR [CogsAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                "CK_SalesInvoiceLines_ConversionFactor_Positive",
                "[ConversionFactorSnapshot] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_SalesInvoiceLines_BaseQuantity_Positive",
                "[BaseQuantity] > 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.SalesInvoiceId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SkuSnapshot).IsRequired().HasMaxLength(SalesInvoiceLine.SkuSnapshotMaxLength);
        builder.Property(line => line.ProductNameSnapshot).IsRequired().HasMaxLength(SalesInvoiceLine.ProductNameSnapshotMaxLength);

        builder.Property(line => line.Quantity).HasPrecision(18, 3).IsRequired();
        builder.Property(line => line.UnitOfMeasureId).IsRequired(false);
        builder.Property(line => line.UnitNameSnapshot).IsRequired(false).HasMaxLength(SalesInvoiceLine.UnitNameSnapshotMaxLength);
        builder.Property(line => line.ConversionFactorSnapshot).HasPrecision(18, 3).HasDefaultValue(1m).IsRequired();
        builder.Property(line => line.BaseQuantity).HasPrecision(18, 3).IsRequired();
        builder.Property(line => line.UnitPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.GrossLineTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.LineDiscountType).HasConversion<int>().IsRequired();
        builder.Property(line => line.LineDiscountValue).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.LineDiscountAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.NetLineTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.CogsAmount).HasPrecision(18, 2).IsRequired(false);

        // UD-08: Prevent duplicate Product Variant/SKU lines within a Sales Invoice.
        builder.HasIndex(line => new { line.SalesInvoiceId, line.ProductVariantId })
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.SalesInvoiceLineInvoiceVariantUniqueIndex);

        builder.HasOne<SalesInvoice>()
            .WithMany(invoice => invoice.Lines)
            .HasForeignKey(line => line.SalesInvoiceId)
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
