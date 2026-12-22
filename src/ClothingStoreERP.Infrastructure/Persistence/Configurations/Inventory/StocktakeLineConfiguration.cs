using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StocktakeLineConfiguration : IEntityTypeConfiguration<StocktakeLine>
{
    public void Configure(EntityTypeBuilder<StocktakeLine> builder)
    {
        builder.ToTable(InventoryModelConstants.StocktakeLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StocktakeLineSystemSnapshotNonNegativeCheckConstraint,
                "[SystemQuantitySnapshot] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StocktakeLinePhysicalQuantityNonNegativeCheckConstraint,
                "[PhysicalQuantity] IS NULL OR [PhysicalQuantity] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StocktakeLineTotalValueNonNegativeCheckConstraint,
                "[TotalValue] IS NULL OR [TotalValue] >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.StocktakeSessionId).IsRequired();
        builder.Property(line => line.ProductId).IsRequired();
        builder.Property(line => line.ProductVariantId).IsRequired();

        builder.Property(line => line.SystemQuantitySnapshot)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(line => line.PhysicalQuantity)
            .HasPrecision(18, 3)
            .IsRequired(false);

        builder.Property(line => line.AdjustmentMovementId)
            .IsRequired(false);

        builder.Property(line => line.TotalValue)
            .HasPrecision(18, 2)
            .IsRequired(false);

        builder.Property(line => line.Notes)
            .IsRequired(false)
            .HasMaxLength(StocktakeLine.NotesMaxLength);

        builder.Ignore(line => line.VarianceQuantity);

        builder.HasIndex(line => new { line.StocktakeSessionId, line.ProductVariantId })
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.StocktakeLineSessionVariantUniqueIndex);

        builder.HasOne<StocktakeSession>()
            .WithMany(session => session.Lines)
            .HasForeignKey(line => line.StocktakeSessionId)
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

        builder.HasOne<StockMovement>()
            .WithMany()
            .HasForeignKey(line => line.AdjustmentMovementId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
