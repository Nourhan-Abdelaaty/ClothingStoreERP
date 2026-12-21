using ClothingStoreERP.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesPaymentMethodLineConfiguration : IEntityTypeConfiguration<SalesPaymentMethodLine>
{
    public void Configure(EntityTypeBuilder<SalesPaymentMethodLine> builder)
    {
        builder.ToTable(SalesModelConstants.SalesPaymentMethodLinesTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesPaymentMethodLineAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.SalesPaymentId).IsRequired();
        builder.Property(line => line.PaymentMethod).HasConversion<int>().IsRequired();
        builder.Property(line => line.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.ReferenceNumber)
            .IsRequired(false)
            .HasMaxLength(SalesPaymentMethodLine.ReferenceNumberMaxLength);

        builder.HasOne<SalesPayment>()
            .WithMany(payment => payment.MethodLines)
            .HasForeignKey(line => line.SalesPaymentId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
