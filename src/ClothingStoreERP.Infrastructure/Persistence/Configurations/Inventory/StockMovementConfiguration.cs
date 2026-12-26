using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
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
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockMovementUnitCostNonNegativeCheckConstraint,
                "[UnitCostSnapshot] IS NULL OR [UnitCostSnapshot] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockMovementTotalCostNonNegativeCheckConstraint,
                "[TotalCost] IS NULL OR [TotalCost] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockMovementValueBalanceAfterNonNegativeCheckConstraint,
                "[ValueBalanceAfter] IS NULL OR [ValueBalanceAfter] >= 0");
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

        builder.Property(movement => movement.PurchaseInvoiceId)
            .IsRequired(false);

        builder.Property(movement => movement.PurchaseReturnId)
            .IsRequired(false);

        builder.Property(movement => movement.SalesInvoiceId)
            .IsRequired(false);

        builder.Property(movement => movement.SalesReturnId)
            .IsRequired(false);

        builder.Property(movement => movement.StockTransferId)
            .IsRequired(false);

        builder.Property(movement => movement.OccurredAtUtc)
            .IsRequired();

        builder.Property(movement => movement.PerformedByUserId)
            .IsRequired()
            .HasMaxLength(StockMovement.PerformedByUserIdMaxLength);

        builder.Property(movement => movement.UnitCostSnapshot)
            .HasPrecision(18, 6)
            .IsRequired(false);

        builder.Property(movement => movement.TotalCost)
            .HasPrecision(18, 2)
            .IsRequired(false);

        builder.Property(movement => movement.ValueBalanceAfter)
            .HasPrecision(18, 2)
            .IsRequired(false);

        builder.Property(movement => movement.AdjustmentCategory)
            .HasConversion<int>()
            .IsRequired(false);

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

        builder.HasIndex(movement => new { movement.WarehouseId, movement.PurchaseInvoiceId, movement.ProductVariantId })
            .IsUnique()
            .HasFilter("[PurchaseInvoiceId] IS NOT NULL AND [MovementType] = 3")
            .HasDatabaseName(InventoryModelConstants.StockMovementPurchaseInvoiceUniqueIndex);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.PurchaseReturnId, movement.ProductVariantId })
            .IsUnique()
            .HasFilter("[PurchaseReturnId] IS NOT NULL AND [MovementType] = 4")
            .HasDatabaseName(InventoryModelConstants.StockMovementPurchaseReturnUniqueIndex);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.SalesInvoiceId, movement.ProductVariantId })
            .IsUnique()
            .HasFilter("[SalesInvoiceId] IS NOT NULL AND [MovementType] = 5")
            .HasDatabaseName(InventoryModelConstants.StockMovementSalesInvoiceUniqueIndex);

        builder.HasIndex(movement => new { movement.WarehouseId, movement.SalesReturnId, movement.ProductVariantId })
            .IsUnique()
            .HasFilter("[SalesReturnId] IS NOT NULL AND [MovementType] = 6")
            .HasDatabaseName(InventoryModelConstants.StockMovementSalesReturnUniqueIndex);

        builder.HasIndex(
                movement => new { movement.WarehouseId, movement.StockTransferId, movement.ProductVariantId },
                InventoryModelConstants.StockMovementTransferOutUniqueIndex)
            .IsUnique()
            .HasFilter("[StockTransferId] IS NOT NULL AND [MovementType] = 7");

        builder.HasIndex(
                movement => new { movement.WarehouseId, movement.StockTransferId, movement.ProductVariantId },
                InventoryModelConstants.StockMovementTransferInUniqueIndex)
            .IsUnique()
            .HasFilter("[StockTransferId] IS NOT NULL AND [MovementType] = 8");

        builder.HasIndex(movement => movement.StockTransferId)
            .HasFilter("[StockTransferId] IS NOT NULL")
            .HasDatabaseName(InventoryModelConstants.StockMovementTransferIndex);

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

        builder.HasOne<PurchaseInvoice>()
            .WithMany()
            .HasForeignKey(movement => movement.PurchaseInvoiceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseReturn>()
            .WithMany()
            .HasForeignKey(movement => movement.PurchaseReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(movement => movement.SalesInvoiceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesReturn>()
            .WithMany()
            .HasForeignKey(movement => movement.SalesReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<StockTransfer>()
            .WithMany()
            .HasForeignKey(movement => movement.StockTransferId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(movement => movement.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
