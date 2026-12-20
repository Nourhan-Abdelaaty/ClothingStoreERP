using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class OpeningBalanceBatchConfiguration : IEntityTypeConfiguration<OpeningBalanceBatch>
{
    public void Configure(EntityTypeBuilder<OpeningBalanceBatch> builder)
    {
        builder.ToTable(InventoryModelConstants.OpeningBalanceBatchesTable);

        builder.HasKey(batch => batch.Id);
        builder.Property(batch => batch.Id).ValueGeneratedNever();

        builder.Property(batch => batch.WarehouseId).IsRequired();

        builder.Property(batch => batch.BatchNumber)
            .IsRequired()
            .HasMaxLength(OpeningBalanceBatch.BatchNumberMaxLength);

        builder.HasIndex(batch => batch.BatchNumber)
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.OpeningBalanceBatchNumberUniqueIndex);

        builder.Property(batch => batch.Notes)
            .IsRequired(false)
            .HasMaxLength(OpeningBalanceBatch.NotesMaxLength);

        builder.Property(batch => batch.PostedAtUtc)
            .IsRequired();

        builder.HasIndex(batch => batch.PostedAtUtc)
            .IsDescending()
            .HasDatabaseName(InventoryModelConstants.OpeningBalanceBatchPostedAtIndex);

        builder.Property(batch => batch.PerformedByUserId)
            .IsRequired()
            .HasMaxLength(OpeningBalanceBatch.PerformedByUserIdMaxLength);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(batch => batch.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(batch => batch.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(batch => batch.Movements)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
