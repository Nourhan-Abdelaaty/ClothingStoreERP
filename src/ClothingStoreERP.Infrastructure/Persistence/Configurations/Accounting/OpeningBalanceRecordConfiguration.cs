using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class OpeningBalanceRecordConfiguration : IEntityTypeConfiguration<OpeningBalanceRecord>
{
    public void Configure(EntityTypeBuilder<OpeningBalanceRecord> builder)
    {
        builder.ToTable(AccountingModelConstants.OpeningBalanceRecordsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.OpeningBalanceReferenceRuleCheckConstraint,
                "([SubledgerType] = 1 AND [ReferenceEntityId] IS NULL) OR ([SubledgerType] <> 1 AND [ReferenceEntityId] IS NOT NULL)");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.OpeningBalanceAmountNonNegativeCheckConstraint,
                "[Amount] >= 0");
        });

        builder.HasKey(record => record.Id);
        builder.Property(record => record.Id).ValueGeneratedNever();

        builder.Property(record => record.SubledgerType).HasConversion<int>().IsRequired();
        builder.Property(record => record.ReferenceEntityId).IsRequired(false);
        builder.Property(record => record.CutoverDate).IsRequired();
        builder.Property(record => record.JournalEntryId).IsRequired();
        builder.Property(record => record.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(record => record.CreatedAtUtc).IsRequired();
        builder.Property(record => record.CreatedByUserId).IsRequired().HasMaxLength(OpeningBalanceRecord.UserIdMaxLength);

        builder.HasIndex(record => new { record.SubledgerType, record.ReferenceEntityId, record.CutoverDate })
            .IsUnique()
            .HasFilter("[ReferenceEntityId] IS NOT NULL")
            .HasDatabaseName(AccountingModelConstants.OpeningBalanceSubledgerUniqueIndex);

        builder.HasIndex(record => new { record.SubledgerType, record.CutoverDate })
            .IsUnique()
            .HasFilter("[SubledgerType] = 1 AND [ReferenceEntityId] IS NULL")
            .HasDatabaseName(AccountingModelConstants.OpeningBalanceGeneralLedgerUniqueIndex);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(record => record.JournalEntryId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(record => record.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
