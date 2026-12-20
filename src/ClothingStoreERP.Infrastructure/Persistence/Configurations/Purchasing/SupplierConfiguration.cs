using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable(PurchasingModelConstants.SuppliersTable);

        builder.HasKey(supplier => supplier.Id);
        builder.Property(supplier => supplier.Id).ValueGeneratedNever();

        builder.Property(supplier => supplier.Name)
            .IsRequired()
            .HasMaxLength(Supplier.NameMaxLength);

        builder.Property<string>(PurchasingModelConstants.NormalizedNameColumn)
            .UseCollation(PurchasingModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(Supplier.NameMaxLength)
            .IsRequired();

        builder.HasIndex(PurchasingModelConstants.NormalizedNameColumn)
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.SupplierNameUniqueIndex);

        builder.Property(supplier => supplier.Phone)
            .IsRequired(false)
            .HasMaxLength(Supplier.PhoneMaxLength);

        builder.Property(supplier => supplier.Email)
            .IsRequired(false)
            .HasMaxLength(Supplier.EmailMaxLength);

        builder.Property(supplier => supplier.Address)
            .IsRequired(false)
            .HasMaxLength(Supplier.AddressMaxLength);

        builder.Property(supplier => supplier.Notes)
            .IsRequired(false)
            .HasMaxLength(Supplier.NotesMaxLength);

        builder.Property(supplier => supplier.IsActive)
            .IsRequired();

        builder.Property(supplier => supplier.CreatedAtUtc)
            .IsRequired();

        builder.Property(supplier => supplier.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(Supplier.UserIdMaxLength);

        builder.Property(supplier => supplier.UpdatedAtUtc)
            .IsRequired(false);

        builder.Property(supplier => supplier.UpdatedByUserId)
            .IsRequired(false)
            .HasMaxLength(Supplier.UserIdMaxLength);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(supplier => supplier.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(supplier => supplier.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
