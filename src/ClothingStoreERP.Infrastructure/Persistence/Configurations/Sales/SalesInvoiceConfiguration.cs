using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable(SalesModelConstants.SalesInvoicesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceSubtotalNonNegativeCheckConstraint,
                "[Subtotal] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceDiscountNonNegativeCheckConstraint,
                "[DiscountAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceDiscountWithinSubtotalCheckConstraint,
                "[DiscountAmount] <= [Subtotal]");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceFinalTotalNonNegativeCheckConstraint,
                "[FinalTotal] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesInvoiceCreditRequiresCustomerCheckConstraint,
                "[SaleType] <> 2 OR [CustomerId] IS NOT NULL");
        });

        builder.HasKey(invoice => invoice.Id);
        builder.Property(invoice => invoice.Id).ValueGeneratedNever();

        builder.Property(invoice => invoice.InvoiceNumber)
            .IsRequired()
            .HasMaxLength(SalesInvoice.InvoiceNumberMaxLength);

        builder.HasIndex(invoice => invoice.InvoiceNumber)
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.SalesInvoiceNumberUniqueIndex);

        builder.Property(invoice => invoice.CustomerId).IsRequired(false);
        builder.Property(invoice => invoice.SaleType).HasConversion<int>().IsRequired();
        builder.Property(invoice => invoice.InvoiceDate).IsRequired();
        builder.Property(invoice => invoice.Status).HasConversion<int>().IsRequired();
        builder.Property(invoice => invoice.DiscountType).HasConversion<int>().IsRequired();

        builder.Property(invoice => invoice.DiscountValue).HasPrecision(18, 2).IsRequired();
        builder.Property(invoice => invoice.Subtotal).HasPrecision(18, 2).IsRequired();
        builder.Property(invoice => invoice.LineDiscountTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(invoice => invoice.InvoiceDiscountAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(invoice => invoice.DiscountAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(invoice => invoice.FinalTotal).HasPrecision(18, 2).IsRequired();

        builder.Property(invoice => invoice.Currency).IsRequired().HasMaxLength(SalesInvoice.CurrencyMaxLength);
        builder.Property(invoice => invoice.Notes).IsRequired(false).HasMaxLength(SalesInvoice.NotesMaxLength);
        builder.Property(invoice => invoice.ExchangeForReturnId).IsRequired(false);

        builder.Property(invoice => invoice.CreatedAtUtc).IsRequired();
        builder.Property(invoice => invoice.CreatedByUserId).IsRequired().HasMaxLength(SalesInvoice.UserIdMaxLength);
        builder.Property(invoice => invoice.UpdatedAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.UpdatedByUserId).IsRequired(false).HasMaxLength(SalesInvoice.UserIdMaxLength);
        builder.Property(invoice => invoice.ApprovedAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.ApprovedByUserId).IsRequired(false).HasMaxLength(SalesInvoice.UserIdMaxLength);
        builder.Property(invoice => invoice.CancelledAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.CancelledByUserId).IsRequired(false).HasMaxLength(SalesInvoice.UserIdMaxLength);

        builder.Property<byte[]>(SalesModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.Ignore(invoice => invoice.IsWalkIn);

        builder.HasIndex(invoice => new { invoice.CustomerId, invoice.InvoiceDate })
            .IsDescending(false, true)
            .HasDatabaseName(SalesModelConstants.SalesInvoiceCustomerDateIndex);

        builder.HasIndex(invoice => new { invoice.Status, invoice.InvoiceDate })
            .IsDescending(false, true)
            .HasDatabaseName(SalesModelConstants.SalesInvoiceStatusDateIndex);

        builder.HasIndex(invoice => invoice.ExchangeForReturnId)
            .HasFilter("[ExchangeForReturnId] IS NOT NULL")
            .HasDatabaseName(SalesModelConstants.SalesInvoiceExchangeReturnIndex);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(invoice => invoice.CustomerId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesReturn>()
            .WithMany()
            .HasForeignKey(invoice => invoice.ExchangeForReturnId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(invoice => invoice.WarehouseId).IsRequired();
        builder.HasIndex(invoice => invoice.WarehouseId)
            .HasDatabaseName("IX_SalesInvoices_WarehouseId");
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(invoice => invoice.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(invoice => invoice.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(invoice => invoice.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(invoice => invoice.ApprovedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(invoice => invoice.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(invoice => invoice.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
