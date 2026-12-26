using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class PurchaseReturnConfiguration : IEntityTypeConfiguration<PurchaseReturn>
{
    public void Configure(EntityTypeBuilder<PurchaseReturn> builder)
    {
        builder.ToTable(PurchasingModelConstants.PurchaseReturnsTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseReturnTotalNonNegativeCheckConstraint,
                "[TotalReturnAmount] >= 0"));

        builder.HasKey(purchaseReturn => purchaseReturn.Id);
        builder.Property(purchaseReturn => purchaseReturn.Id).ValueGeneratedNever();

        builder.Property(purchaseReturn => purchaseReturn.ReturnNumber)
            .IsRequired()
            .HasMaxLength(PurchaseReturn.ReturnNumberMaxLength);

        builder.HasIndex(purchaseReturn => purchaseReturn.ReturnNumber)
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.PurchaseReturnNumberUniqueIndex);

        builder.Property(purchaseReturn => purchaseReturn.PurchaseInvoiceId).IsRequired();
        builder.Property(purchaseReturn => purchaseReturn.SupplierId).IsRequired();
        builder.Property(purchaseReturn => purchaseReturn.ReturnDate).IsRequired();

        builder.Property(purchaseReturn => purchaseReturn.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(purchaseReturn => purchaseReturn.Reason)
            .IsRequired()
            .HasMaxLength(PurchaseReturn.ReasonMaxLength);

        builder.Property(purchaseReturn => purchaseReturn.Notes)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturn.NotesMaxLength);

        builder.Property(purchaseReturn => purchaseReturn.TotalReturnAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(purchaseReturn => purchaseReturn.CreatedAtUtc).IsRequired();
        builder.Property(purchaseReturn => purchaseReturn.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(PurchaseReturn.UserIdMaxLength);

        builder.Property(purchaseReturn => purchaseReturn.UpdatedAtUtc).IsRequired(false);
        builder.Property(purchaseReturn => purchaseReturn.UpdatedByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturn.UserIdMaxLength);

        builder.Property(purchaseReturn => purchaseReturn.ApprovedAtUtc).IsRequired(false);
        builder.Property(purchaseReturn => purchaseReturn.ApprovedByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturn.UserIdMaxLength);

        builder.Property(purchaseReturn => purchaseReturn.CancelledAtUtc).IsRequired(false);
        builder.Property(purchaseReturn => purchaseReturn.CancelledByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseReturn.UserIdMaxLength);

        builder.Property<byte[]>(PurchasingModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.HasIndex(purchaseReturn => new { purchaseReturn.PurchaseInvoiceId, purchaseReturn.Status })
            .HasDatabaseName(PurchasingModelConstants.PurchaseReturnInvoiceStatusIndex);

        builder.HasIndex(purchaseReturn => new { purchaseReturn.SupplierId, purchaseReturn.ReturnDate })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.PurchaseReturnSupplierDateIndex);

        builder.HasOne<PurchaseInvoice>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.PurchaseInvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.SupplierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(purchaseReturn => purchaseReturn.WarehouseId).IsRequired();
        builder.HasIndex(purchaseReturn => purchaseReturn.WarehouseId)
            .HasDatabaseName("IX_PurchaseReturns_WarehouseId");
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.ApprovedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(purchaseReturn => purchaseReturn.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(purchaseReturn => purchaseReturn.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
