using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesReturnLineConfiguration : IEntityTypeConfiguration<SalesReturnLine>
{
    public void Configure(EntityTypeBuilder<SalesReturnLine> builder)
    {
        builder.ToTable(SalesModelConstants.SalesReturnLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_SalesReturnLines_ReversedCogsAmount_NonNegative",
                "[ReversedCogsAmount] IS NULL OR [ReversedCogsAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                "CK_SalesReturnLines_ConversionFactor_Positive",
                "[ConversionFactorSnapshot] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_SalesReturnLines_BaseQuantity_Positive",
                "[BaseQuantity] > 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.SalesReturnId).IsRequired();
        builder.Property(line => line.SalesInvoiceLineId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SkuSnapshot).IsRequired().HasMaxLength(SalesReturnLine.SkuSnapshotMaxLength);
        builder.Property(line => line.Quantity).HasPrecision(18, 3).IsRequired();
        builder.Property(line => line.UnitOfMeasureId).IsRequired(false);
        builder.Property(line => line.UnitNameSnapshot).IsRequired(false).HasMaxLength(SalesReturnLine.UnitNameSnapshotMaxLength);
        builder.Property(line => line.ConversionFactorSnapshot).HasPrecision(18, 3).HasDefaultValue(1m).IsRequired();
        builder.Property(line => line.BaseQuantity).HasPrecision(18, 3).IsRequired();
        builder.Property(line => line.UnitRefundAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.ReturnAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.ReversedCogsAmount).HasPrecision(18, 2).IsRequired(false);
        builder.Property(line => line.Notes).IsRequired(false).HasMaxLength(SalesReturnLine.NotesMaxLength);

        builder.HasIndex(line => new { line.SalesReturnId, line.SalesInvoiceLineId })
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.SalesReturnLineReturnInvoiceLineUniqueIndex);

        builder.HasOne<SalesReturn>()
            .WithMany(salesReturn => salesReturn.Lines)
            .HasForeignKey(line => line.SalesReturnId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesInvoiceLine>()
            .WithMany()
            .HasForeignKey(line => line.SalesInvoiceLineId)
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
