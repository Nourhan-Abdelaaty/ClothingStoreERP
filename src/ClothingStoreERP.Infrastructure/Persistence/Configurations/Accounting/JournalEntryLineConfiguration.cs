using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class JournalEntryLineConfiguration : IEntityTypeConfiguration<JournalEntryLine>
{
    public void Configure(EntityTypeBuilder<JournalEntryLine> builder)
    {
        builder.ToTable(AccountingModelConstants.JournalEntryLinesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryLineNonNegativeCheckConstraint,
                "[Debit] >= 0 AND [Credit] >= 0");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryLineSingleSideCheckConstraint,
                "([Debit] > 0 AND [Credit] = 0) OR ([Credit] > 0 AND [Debit] = 0)");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryLineTaxNonNegativeCheckConstraint,
                "[TaxAmount] IS NULL OR [TaxAmount] >= 0");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.JournalEntryId).IsRequired();
        builder.Property(line => line.LineNumber).IsRequired();
        builder.Property(line => line.AccountId).IsRequired();
        builder.Property(line => line.AccountCodeSnapshot).IsRequired().HasMaxLength(JournalEntryLine.AccountCodeSnapshotMaxLength);
        builder.Property(line => line.AccountNameSnapshot).IsRequired().HasMaxLength(JournalEntryLine.AccountNameSnapshotMaxLength);
        builder.Property(line => line.Debit).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.Credit).HasPrecision(18, 2).IsRequired();
        builder.Property(line => line.Description).IsRequired(false).HasMaxLength(JournalEntryLine.DescriptionMaxLength);
        builder.Property(line => line.CustomerId).IsRequired(false);
        builder.Property(line => line.SupplierId).IsRequired(false);
        builder.Property(line => line.TaxAmount).HasPrecision(18, 2).IsRequired(false);
        builder.Property(line => line.TaxCode).IsRequired(false).HasMaxLength(JournalEntryLine.TaxCodeMaxLength);

        builder.HasIndex(line => new { line.JournalEntryId, line.LineNumber })
            .IsUnique()
            .HasDatabaseName(AccountingModelConstants.JournalEntryLineNumberUniqueIndex);

        builder.HasIndex(line => line.AccountId)
            .HasDatabaseName(AccountingModelConstants.JournalEntryLineAccountIndex);

        builder.HasIndex(line => line.CustomerId)
            .HasDatabaseName(AccountingModelConstants.JournalEntryLineCustomerIndex);

        builder.HasIndex(line => line.SupplierId)
            .HasDatabaseName(AccountingModelConstants.JournalEntryLineSupplierIndex);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(line => line.AccountId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(line => line.CustomerId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(line => line.SupplierId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
