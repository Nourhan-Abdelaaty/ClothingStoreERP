using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class CustomerCreditEntryConfiguration : IEntityTypeConfiguration<CustomerCreditEntry>
{
    public void Configure(EntityTypeBuilder<CustomerCreditEntry> builder)
    {
        builder.ToTable(SalesModelConstants.CustomerCreditEntriesTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.CustomerCreditEntryAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();

        // EC-01 / UD-06: Non-nullable CustomerId enforces registered customers only at the schema level.
        builder.Property(entry => entry.CustomerId).IsRequired();
        builder.Property(entry => entry.EntryType).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Direction).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(entry => entry.SalesReturnId).IsRequired(false);
        builder.Property(entry => entry.SalesPaymentId).IsRequired(false);
        builder.Property(entry => entry.SalesInvoiceId).IsRequired(false);
        builder.Property(entry => entry.Notes).IsRequired(false).HasMaxLength(CustomerCreditEntry.NotesMaxLength);
        builder.Property(entry => entry.OccurredAtUtc).IsRequired();
        builder.Property(entry => entry.PerformedByUserId).IsRequired().HasMaxLength(CustomerCreditEntry.UserIdMaxLength);

        builder.Ignore(entry => entry.SignedAmount);

        builder.HasIndex(entry => new { entry.CustomerId, entry.OccurredAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName(SalesModelConstants.CustomerCreditEntryCustomerDateIndex);

        builder.HasIndex(entry => new { entry.SalesPaymentId, entry.EntryType })
            .IsUnique()
            .HasFilter("[SalesPaymentId] IS NOT NULL")
            .HasDatabaseName(SalesModelConstants.CustomerCreditEntryPaymentTypeUniqueIndex);

        builder.HasIndex(entry => new { entry.SalesReturnId, entry.EntryType })
            .IsUnique()
            .HasFilter("[SalesReturnId] IS NOT NULL")
            .HasDatabaseName(SalesModelConstants.CustomerCreditEntryReturnTypeUniqueIndex);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(entry => entry.CustomerId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesReturn>()
            .WithMany()
            .HasForeignKey(entry => entry.SalesReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesPayment>()
            .WithMany()
            .HasForeignKey(entry => entry.SalesPaymentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(entry => entry.SalesInvoiceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entry => entry.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
