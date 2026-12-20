using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class StocktakeSessionConfiguration : IEntityTypeConfiguration<StocktakeSession>
{
    public void Configure(EntityTypeBuilder<StocktakeSession> builder)
    {
        builder.ToTable(InventoryModelConstants.StocktakeSessionsTable);

        builder.HasKey(session => session.Id);
        builder.Property(session => session.Id).ValueGeneratedNever();

        builder.Property(session => session.WarehouseId).IsRequired();

        builder.Property(session => session.ReferenceNumber)
            .IsRequired()
            .HasMaxLength(StocktakeSession.ReferenceNumberMaxLength);

        builder.HasIndex(session => session.ReferenceNumber)
            .IsUnique()
            .HasDatabaseName(InventoryModelConstants.StocktakeReferenceNumberUniqueIndex);

        builder.Property(session => session.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(session => session.Notes)
            .IsRequired(false)
            .HasMaxLength(StocktakeSession.NotesMaxLength);

        builder.Property(session => session.StartedAtUtc)
            .IsRequired();

        builder.Property(session => session.StartedByUserId)
            .IsRequired()
            .HasMaxLength(StocktakeSession.UserIdMaxLength);

        builder.Property(session => session.PostedAtUtc)
            .IsRequired(false);

        builder.Property(session => session.PostedByUserId)
            .IsRequired(false)
            .HasMaxLength(StocktakeSession.UserIdMaxLength);

        builder.Property(session => session.CancelledAtUtc)
            .IsRequired(false);

        builder.Property(session => session.CancelledByUserId)
            .IsRequired(false)
            .HasMaxLength(StocktakeSession.UserIdMaxLength);

        builder.HasIndex(session => new { session.Status, session.StartedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName(InventoryModelConstants.StocktakeStatusStartedAtIndex);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(session => session.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(session => session.StartedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(session => session.PostedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(session => session.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(session => session.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
