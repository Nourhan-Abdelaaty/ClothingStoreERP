using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable(InventoryModelConstants.StockBalancesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockBalanceNonNegativeCheckConstraint,
                "[QuantityOnHand] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockBalanceRemainingValueNonNegativeCheckConstraint,
                "[RemainingValue] >= 0");
            tableBuilder.HasCheckConstraint(
                InventoryModelConstants.StockBalanceZeroQtyZeroValueCheckConstraint,
                "[QuantityOnHand] > 0 OR [RemainingValue] = 0");
        });

        builder.HasKey(balance => balance.Id);
        builder.Property(balance => balance.Id).ValueGeneratedNever();

        builder.Property(balance => balance.WarehouseId).IsRequired();
        builder.Property(balance => balance.ProductId).IsRequired();
        builder.Property(balance => balance.ProductVariantId).IsRequired();

        builder.Property(balance => balance.QuantityOnHand)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(balance => balance.RemainingValue)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Ignore(balance => balance.CurrentUnitCost);

        builder.Property(balance => balance.UpdatedAtUtc)
            .IsRequired();

        builder.Property<byte[]>(InventoryModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.HasIndex(balance => new { balance.WarehouseId, balance.ProductVariantId })
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.StockBalanceWarehouseVariantUniqueIndex);

        builder.HasIndex(balance => new { balance.ProductId, balance.WarehouseId })
            .HasDatabaseName(InventoryModelConstants.StockBalanceProductWarehouseIndex);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(balance => balance.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(balance => balance.ProductId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(balance => balance.ProductVariantId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
