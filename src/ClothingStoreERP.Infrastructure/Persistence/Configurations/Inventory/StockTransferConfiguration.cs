using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable(InventoryModelConstants.StockTransfersTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_StockTransfers_DifferentWarehouses",
                "[FromWarehouseId] <> [ToWarehouseId]");
        });

        builder.HasKey(transfer => transfer.Id);
        builder.Property(transfer => transfer.Id).ValueGeneratedNever();

        builder.Property(transfer => transfer.TransferNumber)
            .IsRequired()
            .HasMaxLength(StockTransfer.TransferNumberMaxLength);

        builder.HasIndex(transfer => transfer.TransferNumber)
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.StockTransferNumberUniqueIndex);

        builder.Property(transfer => transfer.FromWarehouseId).IsRequired();
        builder.Property(transfer => transfer.ToWarehouseId).IsRequired();
        builder.Property(transfer => transfer.TransferDate).IsRequired();

        builder.Property(transfer => transfer.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.HasIndex(transfer => new { transfer.Status, transfer.TransferDate })
            .HasDatabaseName(InventoryModelConstants.StockTransferStatusDateIndex);

        builder.Property(transfer => transfer.Notes)
            .IsRequired(false)
            .HasMaxLength(StockTransfer.NotesMaxLength);

        builder.Property(transfer => transfer.CreatedAtUtc).IsRequired();
        builder.Property(transfer => transfer.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(StockTransfer.UserIdMaxLength);

        builder.Property(transfer => transfer.PostedAtUtc).IsRequired(false);
        builder.Property(transfer => transfer.PostedByUserId)
            .IsRequired(false)
            .HasMaxLength(StockTransfer.UserIdMaxLength);

        builder.Property(transfer => transfer.CancelledAtUtc).IsRequired(false);
        builder.Property(transfer => transfer.CancelledByUserId)
            .IsRequired(false)
            .HasMaxLength(StockTransfer.UserIdMaxLength);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(transfer => transfer.FromWarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(transfer => transfer.ToWarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(transfer => transfer.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(transfer => transfer.PostedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(transfer => transfer.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(transfer => transfer.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
