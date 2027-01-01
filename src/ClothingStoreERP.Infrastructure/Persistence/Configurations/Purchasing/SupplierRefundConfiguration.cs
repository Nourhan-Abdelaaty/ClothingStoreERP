using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class SupplierRefundConfiguration : IEntityTypeConfiguration<SupplierRefund>
{
    public void Configure(EntityTypeBuilder<SupplierRefund> builder)
    {
        builder.ToTable(PurchasingModelConstants.SupplierRefundsTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.SupplierRefundAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(refund => refund.Id);
        builder.Property(refund => refund.Id).ValueGeneratedNever();

        builder.Property(refund => refund.RefundNumber).IsRequired().HasMaxLength(SupplierRefund.RefundNumberMaxLength);
        builder.Property(refund => refund.SupplierId).IsRequired();
        builder.Property(refund => refund.PurchaseReturnId).IsRequired(false);
        builder.Property(refund => refund.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(refund => refund.Currency).IsRequired().HasMaxLength(SupplierRefund.CurrencyMaxLength);
        builder.Property(refund => refund.RefundDate).IsRequired();
        builder.Property(refund => refund.PaymentMethod).HasConversion<int>().IsRequired();
        builder.Property(refund => refund.Status).HasConversion<int>().HasDefaultValue(SupplierRefundStatus.Active).HasSentinel((SupplierRefundStatus)0).IsRequired();
        builder.Property(refund => refund.ReferenceNumber).IsRequired(false).HasMaxLength(SupplierRefund.ReferenceNumberMaxLength);
        builder.Property(refund => refund.Notes).IsRequired(false).HasMaxLength(SupplierRefund.NotesMaxLength);
        builder.Property(refund => refund.CreatedAtUtc).IsRequired();
        builder.Property(refund => refund.CreatedByUserId).IsRequired().HasMaxLength(SupplierRefund.UserIdMaxLength);
        builder.Property(refund => refund.VoidedAtUtc).IsRequired(false);
        builder.Property(refund => refund.VoidedByUserId).IsRequired(false).HasMaxLength(SupplierRefund.UserIdMaxLength);
        builder.Property(refund => refund.VoidReason).IsRequired(false).HasMaxLength(SupplierRefund.VoidReasonMaxLength);

        builder.Property<byte[]>(PurchasingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.HasIndex(refund => refund.RefundNumber)
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.SupplierRefundNumberUniqueIndex);

        builder.HasIndex(refund => new { refund.SupplierId, refund.RefundDate })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.SupplierRefundSupplierDateIndex);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(refund => refund.SupplierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PurchaseReturn>()
            .WithMany()
            .HasForeignKey(refund => refund.PurchaseReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(refund => refund.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(refund => refund.VoidedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
