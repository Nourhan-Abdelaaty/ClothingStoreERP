using ClothingStoreERP.Domain.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class JournalNumberSequenceConfiguration : IEntityTypeConfiguration<JournalNumberSequence>
{
    public void Configure(EntityTypeBuilder<JournalNumberSequence> builder)
    {
        builder.ToTable(AccountingModelConstants.JournalNumberSequencesTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.SequenceNonNegativeCheckConstraint,
                "[LastNumber] >= 0"));

        builder.HasKey(seq => seq.FiscalYear);
        builder.Property(seq => seq.FiscalYear).ValueGeneratedNever();
        builder.Property(seq => seq.LastNumber).IsRequired();
        builder.Property(seq => seq.UpdatedAtUtc).IsRequired();
        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();
    }
}
