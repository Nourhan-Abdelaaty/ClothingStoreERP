using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal sealed class PurchaseInvoiceConfiguration : IEntityTypeConfiguration<PurchaseInvoice>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoice> builder)
    {
        builder.ToTable(PurchasingModelConstants.PurchaseInvoicesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceSubtotalNonNegativeCheckConstraint,
                "[Subtotal] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceDiscountAmountNonNegativeCheckConstraint,
                "[DiscountAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceFinalTotalNonNegativeCheckConstraint,
                "[FinalTotal] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceInitialPaidNonNegativeCheckConstraint,
                "[InitialPaidAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                PurchasingModelConstants.PurchaseInvoiceInitialPaidWithinTotalCheckConstraint,
                "[InitialPaidAmount] <= [FinalTotal]");
        });

        builder.HasKey(invoice => invoice.Id);
        builder.Property(invoice => invoice.Id).ValueGeneratedNever();

        builder.Property(invoice => invoice.InvoiceNumber)
            .IsRequired()
            .HasMaxLength(PurchaseInvoice.InvoiceNumberMaxLength);

        builder.HasIndex(invoice => invoice.InvoiceNumber)
            .IsUnique()
            .HasDatabaseName(PurchasingModelConstants.PurchaseInvoiceNumberUniqueIndex);

        builder.Property(invoice => invoice.SupplierId).IsRequired();

        builder.Property(invoice => invoice.SupplierInvoiceNumber)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoice.SupplierInvoiceNumberMaxLength);

        builder.Property<string?>(PurchasingModelConstants.NormalizedSupplierInvoiceNumberColumn)
            .UseCollation(PurchasingModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(PurchaseInvoice.SupplierInvoiceNumberMaxLength)
            .IsRequired(false);

        builder.HasIndex(
                nameof(PurchaseInvoice.SupplierId),
                PurchasingModelConstants.NormalizedSupplierInvoiceNumberColumn)
            .IsUnique()
            .HasFilter("[NormalizedSupplierInvoiceNumber] IS NOT NULL AND [Status] <> 3")
            .HasDatabaseName(PurchasingModelConstants.PurchaseInvoiceSupplierNumberUniqueIndex);

        builder.Property(invoice => invoice.InvoiceDate).IsRequired();

        builder.Property(invoice => invoice.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(invoice => invoice.DiscountType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(invoice => invoice.DiscountValue)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(invoice => invoice.Subtotal)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(invoice => invoice.DiscountAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(invoice => invoice.FinalTotal)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(invoice => invoice.InitialPaidAmount)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(invoice => invoice.InitialPaymentMethod)
            .HasConversion<int?>()
            .IsRequired(false);

        builder.Property(invoice => invoice.InitialPaymentReferenceNumber)
            .IsRequired(false)
            .HasMaxLength(SupplierPayment.ReferenceNumberMaxLength);

        builder.Property(invoice => invoice.Currency)
            .IsRequired()
            .HasMaxLength(PurchaseInvoice.CurrencyMaxLength);

        builder.Property(invoice => invoice.Notes)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoice.NotesMaxLength);

        builder.Property(invoice => invoice.CreatedAtUtc).IsRequired();
        builder.Property(invoice => invoice.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(PurchaseInvoice.UserIdMaxLength);

        builder.Property(invoice => invoice.UpdatedAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.UpdatedByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoice.UserIdMaxLength);

        builder.Property(invoice => invoice.ApprovedAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.ApprovedByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoice.UserIdMaxLength);

        builder.Property(invoice => invoice.CancelledAtUtc).IsRequired(false);
        builder.Property(invoice => invoice.CancelledByUserId)
            .IsRequired(false)
            .HasMaxLength(PurchaseInvoice.UserIdMaxLength);

        builder.Property<byte[]>(PurchasingModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.HasIndex(invoice => new { invoice.SupplierId, invoice.InvoiceDate })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.PurchaseInvoiceSupplierDateIndex);

        builder.HasIndex(invoice => new { invoice.Status, invoice.InvoiceDate })
            .IsDescending(false, true)
            .HasDatabaseName(PurchasingModelConstants.PurchaseInvoiceStatusDateIndex);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(invoice => invoice.SupplierId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(invoice => invoice.WarehouseId).IsRequired();
        builder.HasIndex(invoice => invoice.WarehouseId)
            .HasDatabaseName("IX_PurchaseInvoices_WarehouseId");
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
