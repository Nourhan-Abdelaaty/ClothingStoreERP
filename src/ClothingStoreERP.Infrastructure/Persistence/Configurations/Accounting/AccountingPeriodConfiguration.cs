using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountingPeriodConfiguration : IEntityTypeConfiguration<AccountingPeriod>
{
    public void Configure(EntityTypeBuilder<AccountingPeriod> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountingPeriodsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.PeriodDateRangeCheckConstraint,
                "[EndDate] >= [StartDate]");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.PeriodMonthRangeCheckConstraint,
                "([Month] IS NULL AND [ParentAnnualPeriodId] IS NULL) OR ([Month] BETWEEN 1 AND 12 AND [ParentAnnualPeriodId] IS NOT NULL)");
        });

        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).ValueGeneratedNever();

        builder.Property(period => period.FiscalYear).IsRequired();
        builder.Property(period => period.Month).IsRequired(false);
        builder.Property(period => period.ParentAnnualPeriodId).IsRequired(false);
        builder.Property(period => period.StartDate).IsRequired();
        builder.Property(period => period.EndDate).IsRequired();
        builder.Property(period => period.Status).HasConversion<int>().IsRequired();
        builder.Property(period => period.ClosedAtUtc).IsRequired(false);
        builder.Property(period => period.ClosedByUserId).IsRequired(false).HasMaxLength(AccountingPeriod.UserIdMaxLength);
        builder.Property(period => period.ReopenedAtUtc).IsRequired(false);
        builder.Property(period => period.ReopenedByUserId).IsRequired(false).HasMaxLength(AccountingPeriod.UserIdMaxLength);
        builder.Property(period => period.LastReopenReason).IsRequired(false).HasMaxLength(AccountingPeriod.ReopenReasonMaxLength);

        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.Ignore(period => period.IsAnnual);
        builder.Ignore(period => period.IsOpen);

        builder.HasIndex(period => period.FiscalYear)
            .IsUnique()
            .HasFilter("[Month] IS NULL")
            .HasDatabaseName(AccountingModelConstants.PeriodAnnualUniqueIndex);

        builder.HasIndex(period => new { period.FiscalYear, period.Month })
            .IsUnique()
            .HasFilter("[Month] IS NOT NULL")
            .HasDatabaseName(AccountingModelConstants.PeriodMonthlyUniqueIndex);

        builder.HasOne<AccountingPeriod>()
            .WithMany()
            .HasForeignKey(period => period.ParentAnnualPeriodId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(period => period.ClosedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(period => period.ReopenedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
