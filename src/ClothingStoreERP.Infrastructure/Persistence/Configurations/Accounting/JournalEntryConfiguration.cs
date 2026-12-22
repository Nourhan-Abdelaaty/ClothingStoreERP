using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable(AccountingModelConstants.JournalEntriesTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryTotalsCheckConstraint,
                "[TotalDebit] >= 0 AND [TotalCredit] >= 0");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryPostedBalancedCheckConstraint,
                "[Status] <> 2 OR ([EntryNumber] IS NOT NULL AND [TotalDebit] > 0 AND [TotalDebit] = [TotalCredit])");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.JournalEntryReversalRefCheckConstraint,
                "([IsReversal] = 0 AND [ReversalOfJournalEntryId] IS NULL) OR ([IsReversal] = 1 AND [ReversalOfJournalEntryId] IS NOT NULL)");
        });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();

        builder.Property(entry => entry.EntryNumber).IsRequired(false).HasMaxLength(JournalEntry.EntryNumberMaxLength);
        builder.Property(entry => entry.EntryDate).IsRequired();
        builder.Property(entry => entry.FiscalYear).IsRequired();
        builder.Property(entry => entry.AccountingPeriodId).IsRequired();
        builder.Property(entry => entry.Currency).IsRequired().HasMaxLength(JournalEntry.CurrencyMaxLength);
        builder.Property(entry => entry.EntryType).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Status).HasConversion<int>().IsRequired();
        builder.Property(entry => entry.Description).IsRequired().HasMaxLength(JournalEntry.DescriptionMaxLength);
        builder.Property(entry => entry.Notes).IsRequired(false).HasMaxLength(JournalEntry.NotesMaxLength);
        builder.Property(entry => entry.TotalDebit).HasPrecision(18, 2).IsRequired();
        builder.Property(entry => entry.TotalCredit).HasPrecision(18, 2).IsRequired();

        builder.Property(entry => entry.SourceModule).IsRequired(false).HasMaxLength(JournalEntry.SourceModuleMaxLength);
        builder.Property(entry => entry.SourceDocumentType).IsRequired(false).HasMaxLength(JournalEntry.SourceDocumentTypeMaxLength);
        builder.Property(entry => entry.SourceDocumentId).IsRequired(false);
        builder.Property(entry => entry.SourceDocumentNumber).IsRequired(false).HasMaxLength(JournalEntry.SourceDocumentNumberMaxLength);
        builder.Property(entry => entry.PostingKey).IsRequired(false).HasMaxLength(JournalEntry.PostingKeyMaxLength);
        builder.Property(entry => entry.ReferenceJournalEntryId).IsRequired(false);
        builder.Property(entry => entry.DiscountPostingRole).HasConversion<int>().IsRequired();

        builder.Property(entry => entry.IsReversal).IsRequired();
        builder.Property(entry => entry.ReversalOfJournalEntryId).IsRequired(false);
        builder.Property(entry => entry.ReversalReason).IsRequired(false).HasMaxLength(JournalEntry.ReversalReasonMaxLength);

        builder.Property(entry => entry.CreatedAtUtc).IsRequired();
        builder.Property(entry => entry.CreatedByUserId).IsRequired().HasMaxLength(JournalEntry.UserIdMaxLength);
        builder.Property(entry => entry.PostedAtUtc).IsRequired(false);
        builder.Property(entry => entry.PostedByUserId).IsRequired(false).HasMaxLength(JournalEntry.UserIdMaxLength);
        builder.Property(entry => entry.CancelledAtUtc).IsRequired(false);
        builder.Property(entry => entry.CancelledByUserId).IsRequired(false).HasMaxLength(JournalEntry.UserIdMaxLength);

        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.Ignore(entry => entry.IsBalanced);

        builder.HasMany(entry => entry.Lines)
            .WithOne()
            .HasForeignKey(line => line.JournalEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(entry => entry.Lines)
            .HasField("_lines")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(entry => entry.EntryNumber)
            .IsUnique()
            .HasFilter("[EntryNumber] IS NOT NULL")
            .HasDatabaseName(AccountingModelConstants.JournalEntryNumberUniqueIndex);

        builder.HasIndex(entry => new { entry.SourceModule, entry.SourceDocumentType, entry.SourceDocumentId, entry.PostingKey })
            .IsUnique()
            .HasFilter("[SourceDocumentId] IS NOT NULL AND [IsReversal] = 0 AND [Status] = 2")
            .HasDatabaseName(AccountingModelConstants.JournalEntrySourceIdempotencyUniqueIndex);

        builder.HasIndex(entry => entry.ReversalOfJournalEntryId)
            .IsUnique()
            .HasFilter("[ReversalOfJournalEntryId] IS NOT NULL")
            .HasDatabaseName(AccountingModelConstants.JournalEntryReversalOfUniqueIndex);

        builder.HasIndex(entry => new { entry.EntryDate, entry.Status })
            .HasDatabaseName(AccountingModelConstants.JournalEntryDateStatusIndex);

        builder.HasIndex(entry => entry.AccountingPeriodId)
            .HasDatabaseName(AccountingModelConstants.JournalEntryPeriodIndex);

        builder.HasOne<AccountingPeriod>()
            .WithMany()
            .HasForeignKey(entry => entry.AccountingPeriodId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(entry => entry.ReferenceJournalEntryId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(entry => entry.ReversalOfJournalEntryId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entry => entry.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entry => entry.PostedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(entry => entry.CancelledByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
