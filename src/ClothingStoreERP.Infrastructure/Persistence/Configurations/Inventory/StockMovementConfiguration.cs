using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable(InventoryModelConstants.StockMovementsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockMovementQuantityPositiveCheckConstraint,
                "[Quantity] > 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockMovementBalanceAfterNonNegativeCheckConstraint,
                "[BalanceAfter] >= 0");
        });

        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).ValueGeneratedNever();

        builder.Property(movement => movement.WarehouseId).IsRequired();
        builder.Property(movement => movement.ProductId).IsRequired();
        builder.Property(movement => movement.ProductVariantId).IsRequired();

        builder.Property(movement => movement.SkuSnapshot)
            .IsRequired()
            .HasMaxLength(StockMovement.SkuSnapshotMaxLength);

        builder.Property(movement => movement.MovementType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(movement => movement.Direction)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(movement => movement.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(movement => movement.BalanceAfter)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(movement => movement.SourceType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(movement => movement.Reason)
            .IsRequired()
            .HasMaxLength(StockMovement.ReasonMaxLength);

        builder.Property(movement => movement.Notes)
            .IsRequired(false)
            .HasMaxLength(StockMovement.NotesMaxLength);

        builder.Property(movement => movement.OpeningBalanceBatchId)
            .IsRequired(false);

        builder.Property(movement => movement.StocktakeSessionId)
            .IsRequired(false);

        builder.Property(movement => movement.OccurredAtUtc)
            .IsRequired();

        builder.Property(movement => movement.PerformedByUserId)
            .IsRequired()
            .HasMaxLength(StockMovement.PerformedByUserIdMaxLength);

        builder.Ignore(movement => movement.SignedQuantityDelta);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.ProductVariantId })
            .IsUnique()
            .HasFilter("[MovementType] = 1")
            .HasDatabaseName(InventoryModelConstants.StockMovementOpeningBalanceUniqueIndex);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.ProductVariantId, movement.OccurredAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName(InventoryModelConstants.StockMovementVariantDateIndex);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.ProductId, movement.OccurredAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName(InventoryModelConstants.StockMovementProductDateIndex);

        builder.HasIndex(movement => movement.OpeningBalanceBatchId)
            .HasFilter("[OpeningBalanceBatchId] IS NOT NULL")
            .HasDatabaseName(InventoryModelConstants.StockMovementBatchIndex);

        builder.HasIndex(movement => movement.StocktakeSessionId)
            .HasFilter("[StocktakeSessionId] IS NOT NULL")
            .HasDatabaseName(InventoryModelConstants.StockMovementStocktakeIndex);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(movement => movement.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(movement => movement.ProductId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(movement => movement.ProductVariantId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OpeningBalanceBatch>()
            .WithMany(batch => batch.Movements)
            .HasForeignKey(movement => movement.OpeningBalanceBatchId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StocktakeSession>()
            .WithMany()
            .HasForeignKey(movement => movement.StocktakeSessionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(movement => movement.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
