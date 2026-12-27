using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Expenses;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Expenses;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable(ExpenseModelConstants.ExpensesTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                ExpenseModelConstants.ExpenseAmountPositiveCheckConstraint,
                "[Amount] > 0"));

        builder.HasKey(expense => expense.Id);
        builder.Property(expense => expense.Id).ValueGeneratedNever();

        builder.Property(expense => expense.ExpenseNumber)
            .IsRequired()
            .HasMaxLength(Expense.ExpenseNumberMaxLength);

        builder.HasIndex(expense => expense.ExpenseNumber)
            .IsUnique()
            .HasDatabaseName(ExpenseModelConstants.ExpenseNumberUniqueIndex);

        builder.Property(expense => expense.ExpenseDate).IsRequired();

        builder.Property(expense => expense.ExpenseAccountId).IsRequired();

        builder.Property(expense => expense.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(expense => expense.Currency)
            .IsRequired()
            .HasMaxLength(Expense.CurrencyMaxLength);

        builder.Property(expense => expense.PaymentMethod)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(expense => expense.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(expense => expense.Payee)
            .IsRequired(false)
            .HasMaxLength(Expense.PayeeMaxLength);

        builder.Property(expense => expense.Description)
            .IsRequired()
            .HasMaxLength(Expense.DescriptionMaxLength);

        builder.Property(expense => expense.ReferenceNumber)
            .IsRequired(false)
            .HasMaxLength(Expense.ReferenceNumberMaxLength);

        builder.Property(expense => expense.Notes)
            .IsRequired(false)
            .HasMaxLength(Expense.NotesMaxLength);

        builder.Property(expense => expense.JournalEntryId).IsRequired(false);
        builder.Property(expense => expense.ReversalJournalEntryId).IsRequired(false);

        builder.Property(expense => expense.CreatedAtUtc).IsRequired();
        builder.Property(expense => expense.CreatedByUserId)
            .IsRequired()
            .HasMaxLength(Expense.UserIdMaxLength);

        builder.Property(expense => expense.VoidedAtUtc).IsRequired(false);
        builder.Property(expense => expense.VoidedByUserId)
            .IsRequired(false)
            .HasMaxLength(Expense.UserIdMaxLength);

        builder.Property(expense => expense.VoidReason)
            .IsRequired(false)
            .HasMaxLength(Expense.VoidReasonMaxLength);

        builder.HasIndex(expense => new { expense.ExpenseDate, expense.Status })
            .IsDescending(true, false)
            .HasDatabaseName(ExpenseModelConstants.ExpenseDateStatusIndex);

        builder.HasIndex(expense => new { expense.ExpenseAccountId, expense.ExpenseDate })
            .IsDescending(false, true)
            .HasDatabaseName(ExpenseModelConstants.ExpenseAccountDateIndex);

        builder.HasIndex(expense => expense.JournalEntryId)
            .HasDatabaseName(ExpenseModelConstants.ExpenseJournalEntryIndex);

        builder.HasIndex(expense => expense.ReversalJournalEntryId)
            .HasDatabaseName(ExpenseModelConstants.ExpenseReversalJournalEntryIndex);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(expense => expense.ExpenseAccountId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(expense => expense.JournalEntryId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(expense => expense.ReversalJournalEntryId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(expense => expense.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(expense => expense.VoidedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
