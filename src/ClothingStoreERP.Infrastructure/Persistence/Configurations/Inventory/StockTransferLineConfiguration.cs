using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StockTransferLineConfiguration : IEntityTypeConfiguration<StockTransferLine>
{
    public void Configure(EntityTypeBuilder<StockTransferLine> builder)
    {
        builder.ToTable(InventoryModelConstants.StockTransferLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferLines_Quantity_Positive",
                "[Quantity] > 0");
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferLines_TotalCost_NonNegative",
                "[TotalCost] IS NULL OR [TotalCost] >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.StockTransferId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SkuSnapshot)
            .IsRequired()
            .HasMaxLength(StockTransferLine.SkuSnapshotMaxLength);

        builder.Property(line => line.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.UnitCostSnapshot)
            .HasPrecision(18, 6)
            .IsRequired(false);

        builder.Property(line => line.TotalCost)
            .HasPrecision(18, 2)
            .IsRequired(false);

        builder.Property(line => line.Notes)
            .IsRequired(false)
            .HasMaxLength(StockTransferLine.NotesMaxLength);

        builder.HasIndex(line => new { line.StockTransferId, line.ProductVariantId })
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.StockTransferLineTransferVariantUniqueIndex);

        builder.HasOne<StockTransfer>()
            .WithMany(transfer => transfer.Lines)
            .HasForeignKey(line => line.StockTransferId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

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
