using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesPaymentConfiguration : IEntityTypeConfiguration<SalesPayment>
{
    public void Configure(EntityTypeBuilder<SalesPayment> builder)
    {
        builder.ToTable(SalesModelConstants.SalesPaymentsTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesPaymentTotalPositiveCheckConstraint,
                "[TotalAmount] > 0"));

        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Id).ValueGeneratedNever();

        builder.Property(payment => payment.PaymentNumber)
            .IsRequired()
            .HasMaxLength(SalesPayment.PaymentNumberMaxLength);

        builder.HasIndex(payment => payment.PaymentNumber)
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.SalesPaymentNumberUniqueIndex);

        builder.Property(payment => payment.SalesInvoiceId).IsRequired();
        builder.Property(payment => payment.CustomerId).IsRequired(false);
        builder.Property(payment => payment.TotalAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(payment => payment.Currency).IsRequired().HasMaxLength(SalesPayment.CurrencyMaxLength);
        builder.Property(payment => payment.PaymentDate).IsRequired();
        builder.Property(payment => payment.Status).HasConversion<int>().IsRequired();
        builder.Property(payment => payment.Notes).IsRequired(false).HasMaxLength(SalesPayment.NotesMaxLength);

        builder.Property(payment => payment.CreatedAtUtc).IsRequired();
        builder.Property(payment => payment.CreatedByUserId).IsRequired().HasMaxLength(SalesPayment.UserIdMaxLength);
        builder.Property(payment => payment.VoidedAtUtc).IsRequired(false);
        builder.Property(payment => payment.VoidedByUserId).IsRequired(false).HasMaxLength(SalesPayment.UserIdMaxLength);
        builder.Property(payment => payment.VoidReason).IsRequired(false).HasMaxLength(SalesPayment.VoidReasonMaxLength);

        builder.Property<byte[]>(SalesModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.Ignore(payment => payment.CustomerCreditAmount);

        builder.HasIndex(payment => new { payment.SalesInvoiceId, payment.Status })
            .HasDatabaseName(SalesModelConstants.SalesPaymentInvoiceStatusIndex);

        builder.HasIndex(payment => new { payment.CustomerId, payment.PaymentDate })
            .IsDescending(false, true)
            .HasDatabaseName(SalesModelConstants.SalesPaymentCustomerDateIndex);

        builder.HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(payment => payment.SalesInvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(payment => payment.CustomerId)
            .IsRequired(false)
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

        builder.Navigation(payment => payment.MethodLines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
