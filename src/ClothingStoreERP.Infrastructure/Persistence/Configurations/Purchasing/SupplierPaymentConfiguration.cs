using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> builder)
    {
        builder.ToTable(PurchasingModelConstants.SupplierPaymentsTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.SupplierPaymentAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Id).ValueGeneratedNever();

        builder.Property(payment => payment.PaymentNumber)
            .IsRequired()
            .HasMaxLength(SupplierPayment.PaymentNumberMaxLength);

        builder.HasIndex(payment => payment.PaymentNumber)
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.SupplierPaymentNumberUniqueIndex);

        builder.Property(payment => payment.PurchaseInvoiceId).IsRequired();
        builder.Property(payment => payment.SupplierId).IsRequired();

        builder.Property(payment => payment.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(payment => payment.Currency)
            .IsRequired()
            .HasMaxLength(SupplierPayment.CurrencyMaxLength);

        builder.Property(payment => payment.PaymentDate).IsRequired();

        builder.Property(payment => payment.PaymentMethod)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(payment => payment.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(payment => payment.ReferenceNumber)
            .IsRequired(false)
            .HasMaxLength(SupplierPayment.ReferenceNumberMaxLength);

        builder.Property(payment => payment.Notes)
            .IsRequired(false)
            .HasMaxLength(SupplierPayment.NotesMaxLength);

        builder.Property(payment => payment.CreatedAtUtc).IsRequired();
        builder.Property(payment => payment.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(SupplierPayment.UserIdMaxLength);

        builder.Property(payment => payment.VoidedAtUtc).IsRequired(false);
        builder.Property(payment => payment.VoidedByUserId)
            .IsRequired(false)
            .HasMaxLength(SupplierPayment.UserIdMaxLength);

        builder.Property(payment => payment.VoidReason)
            .IsRequired(false)
            .HasMaxLength(SupplierPayment.VoidReasonMaxLength);

        builder.HasIndex(payment => new { payment.PurchaseInvoiceId, payment.Status })
            .HasDatabaseName(PurchasingModelConstants.SupplierPaymentInvoiceStatusIndex);

        builder.HasIndex(payment => new { payment.SupplierId, payment.PaymentDate })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.SupplierPaymentSupplierDateIndex);

        builder.HasOne<PurchaseInvoice>()
            .WithMany()
            .HasForeignKey(payment => payment.PurchaseInvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(payment => payment.SupplierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(payment => payment.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(payment => payment.VoidedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
