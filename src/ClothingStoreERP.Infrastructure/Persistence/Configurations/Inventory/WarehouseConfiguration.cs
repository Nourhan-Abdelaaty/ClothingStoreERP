using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable(InventoryModelConstants.WarehousesTable);

        builder.HasKey(warehouse => warehouse.Id);
        builder.Property(warehouse => warehouse.Id).ValueGeneratedNever();

        builder.Property(warehouse => warehouse.Code)
            .IsRequired()
            .HasMaxLength(Warehouse.CodeMaxLength);

        builder.Property<string>(InventoryModelConstants.NormalizedCodeColumn)
            .UseCollation(InventoryModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(Warehouse.CodeMaxLength)
            .IsRequired();

        builder.HasIndex(InventoryModelConstants.NormalizedCodeColumn)
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.WarehouseCodeUniqueIndex);

        builder.Property(warehouse => warehouse.Name)
            .IsRequired()
            .HasMaxLength(Warehouse.NameMaxLength);

        builder.Property(warehouse => warehouse.IsDefault)
            .IsRequired();

        // Guarantees at most one default warehouse row (not that one exists).
        builder.HasIndex(warehouse => warehouse.IsDefault)
            .IsUnique()
            .HasFilter("[IsDefault] = 1")
            .HasDatabaseName(InventoryModelConstants.WarehouseIsDefaultUniqueIndex);

        builder.Property(warehouse => warehouse.IsActive)
            .IsRequired();

        builder.Property(warehouse => warehouse.ResponsibleUserId)
            .IsRequired(false)
            .HasMaxLength(Warehouse.UserIdMaxLength);

        builder.HasIndex(warehouse => warehouse.ResponsibleUserId)
            .HasDatabaseName(InventoryModelConstants.WarehouseResponsibleUserIdIndex);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(warehouse => warehouse.ResponsibleUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
