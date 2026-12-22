using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountingPeriodAuditLogConfiguration : IEntityTypeConfiguration<AccountingPeriodAuditLog>
{
    public void Configure(EntityTypeBuilder<AccountingPeriodAuditLog> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountingPeriodAuditLogsTable);

        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).ValueGeneratedNever();

        builder.Property(log => log.AccountingPeriodId).IsRequired();
        builder.Property(log => log.Action).HasConversion<int>().IsRequired();
        builder.Property(log => log.Reason).IsRequired(false).HasMaxLength(AccountingPeriodAuditLog.ReasonMaxLength);
        builder.Property(log => log.PerformedAtUtc).IsRequired();
        builder.Property(log => log.PerformedByUserId).IsRequired().HasMaxLength(AccountingPeriodAuditLog.UserIdMaxLength);

        builder.HasIndex(log => new { log.AccountingPeriodId, log.PerformedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName(AccountingModelConstants.PeriodAuditPeriodDateIndex);

        builder.HasOne<AccountingPeriod>()
            .WithMany()
            .HasForeignKey(log => log.AccountingPeriodId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(log => log.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
