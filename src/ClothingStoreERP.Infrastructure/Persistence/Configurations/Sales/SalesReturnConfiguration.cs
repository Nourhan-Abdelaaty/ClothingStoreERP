using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> builder)
    {
        builder.ToTable(SalesModelConstants.SalesReturnsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesReturnTotalNonNegativeCheckConstraint,
                "[TotalReturnAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesReturnCashRefundNonNegativeCheckConstraint,
                "[CashRefundAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesReturnCustomerCreditNonNegativeCheckConstraint,
                "[CustomerCreditAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesReturnBalanceReductionNonNegativeCheckConstraint,
                "[BalanceReductionAmount] >= 0");
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.SalesReturnWalkInNoCreditCheckConstraint,
                "[CustomerId] IS NOT NULL OR [CustomerCreditAmount] = 0");
        });

        builder.HasKey(salesReturn => salesReturn.Id);
        builder.Property(salesReturn => salesReturn.Id).ValueGeneratedNever();

        builder.Property(salesReturn => salesReturn.ReturnNumber)
            .IsRequired()
            .HasMaxLength(SalesReturn.ReturnNumberMaxLength);

        builder.HasIndex(salesReturn => salesReturn.ReturnNumber)
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.SalesReturnNumberUniqueIndex);

        builder.Property(salesReturn => salesReturn.SalesInvoiceId).IsRequired();
        builder.Property(salesReturn => salesReturn.CustomerId).IsRequired(false);
        builder.Property(salesReturn => salesReturn.ExchangeSalesInvoiceId).IsRequired(false);
        builder.Property(salesReturn => salesReturn.ReturnDate).IsRequired();
        builder.Property(salesReturn => salesReturn.ReturnType).HasConversion<int>().IsRequired();
        builder.Property(salesReturn => salesReturn.Status).HasConversion<int>().IsRequired();
        builder.Property(salesReturn => salesReturn.Reason).IsRequired().HasMaxLength(SalesReturn.ReasonMaxLength);
        builder.Property(salesReturn => salesReturn.Notes).IsRequired(false).HasMaxLength(SalesReturn.NotesMaxLength);

        builder.Property(salesReturn => salesReturn.TotalReturnAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(salesReturn => salesReturn.CashRefundAmount).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(salesReturn => salesReturn.CustomerCreditAmount).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(salesReturn => salesReturn.BalanceReductionAmount).HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();

        builder.Property(salesReturn => salesReturn.CreatedAtUtc).IsRequired();
        builder.Property(salesReturn => salesReturn.CreatedByUserId).IsRequired().HasMaxLength(SalesReturn.UserIdMaxLength);
        builder.Property(salesReturn => salesReturn.UpdatedAtUtc).IsRequired(false);
        builder.Property(salesReturn => salesReturn.UpdatedByUserId).IsRequired(false).HasMaxLength(SalesReturn.UserIdMaxLength);
        builder.Property(salesReturn => salesReturn.ApprovedAtUtc).IsRequired(false);
        builder.Property(salesReturn => salesReturn.ApprovedByUserId).IsRequired(false).HasMaxLength(SalesReturn.UserIdMaxLength);
        builder.Property(salesReturn => salesReturn.CancelledAtUtc).IsRequired(false);
        builder.Property(salesReturn => salesReturn.CancelledByUserId).IsRequired(false).HasMaxLength(SalesReturn.UserIdMaxLength);

        builder.Property<byte[]>(SalesModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.HasIndex(salesReturn => new { salesReturn.SalesInvoiceId, salesReturn.ReturnDate })
            .IsDescending(false, true)
            .HasDatabaseName(SalesModelConstants.SalesReturnInvoiceDateIndex);

        builder.HasIndex(salesReturn => salesReturn.ExchangeSalesInvoiceId)
            .HasFilter("[ExchangeSalesInvoiceId] IS NOT NULL")
            .HasDatabaseName(SalesModelConstants.SalesReturnExchangeInvoiceIndex);

        builder.HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.SalesInvoiceId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.CustomerId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SalesInvoice>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.ExchangeSalesInvoiceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(salesReturn => salesReturn.WarehouseId).IsRequired();
        builder.HasIndex(salesReturn => salesReturn.WarehouseId)
            .HasDatabaseName("IX_SalesReturns_WarehouseId");
        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.WarehouseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.ApprovedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(salesReturn => salesReturn.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(salesReturn => salesReturn.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
