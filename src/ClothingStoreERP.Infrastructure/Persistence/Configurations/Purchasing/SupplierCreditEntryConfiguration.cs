using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class SupplierCreditEntryConfiguration : IEntityTypeConfiguration<SupplierCreditEntry>
{
    public void Configure(EntityTypeBuilder<SupplierCreditEntry> builder)
    {
        builder.ToTable(PurchasingModelConstants.SupplierCreditEntriesTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.SupplierCreditEntryAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();

        builder.Property(entry => entry.SupplierId).IsRequired();
        builder.Property(entry => entry.EntryType).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Direction).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(entry => entry.PurchaseReturnId).IsRequired(false);
        builder.Property(entry => entry.PurchaseInvoiceId).IsRequired(false);
        builder.Property(entry => entry.SupplierRefundId).IsRequired(false);
        builder.Property(entry => entry.Notes).IsRequired(false).HasMaxLength(SupplierCreditEntry.NotesMaxLength);
        builder.Property(entry => entry.OccurredAtUtc).IsRequired();
        builder.Property(entry => entry.PerformedByUserId).IsRequired().HasMaxLength(SupplierCreditEntry.UserIdMaxLength);

        builder.Ignore(entry => entry.SignedAmount);

        builder.HasIndex(entry => new { entry.SupplierId, entry.OccurredAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.SupplierCreditEntrySupplierDateIndex);

        builder.HasIndex(entry => new { entry.PurchaseReturnId, entry.EntryType })
            .IsUnique()
            .HasFilter("[PurchaseReturnId] IS NOT NULL")
            .HasDatabaseName(PurchasingModelConstants.SupplierCreditEntryReturnTypeUniqueIndex);

        builder.HasIndex(entry => new { entry.SupplierRefundId, entry.EntryType })
            .IsUnique()
            .HasFilter("[SupplierRefundId] IS NOT NULL")
            .HasDatabaseName(PurchasingModelConstants.SupplierCreditEntryRefundTypeUniqueIndex);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(entry => entry.SupplierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseReturn>()
            .WithMany()
            .HasForeignKey(entry => entry.PurchaseReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseInvoice>()
            .WithMany()
            .HasForeignKey(entry => entry.PurchaseInvoiceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SupplierRefund>()
            .WithMany()
            .HasForeignKey(entry => entry.SupplierRefundId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entry => entry.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
