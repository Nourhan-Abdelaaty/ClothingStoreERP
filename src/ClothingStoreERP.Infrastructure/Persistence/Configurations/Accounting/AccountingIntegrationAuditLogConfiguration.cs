using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountingIntegrationAuditLogConfiguration : IEntityTypeConfiguration<AccountingIntegrationAuditLog>
{
    public void Configure(EntityTypeBuilder<AccountingIntegrationAuditLog> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountingIntegrationAuditLogsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.IntegrationAuditTargetInvariantCheckConstraint,
                "[NewPurchasingActive] = [NewSalesActive] AND [NewSalesActive] = [NewInventoryActive]");
        });

        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).ValueGeneratedNever();

        builder.Property(log => log.Action).HasConversion<int>().IsRequired();
        builder.Property(log => log.PreviousPurchasingActive).IsRequired();
        builder.Property(log => log.PreviousSalesActive).IsRequired();
        builder.Property(log => log.PreviousInventoryActive).IsRequired();
        builder.Property(log => log.NewPurchasingActive).IsRequired();
        builder.Property(log => log.NewSalesActive).IsRequired();
        builder.Property(log => log.NewInventoryActive).IsRequired();
        builder.Property(log => log.CutoverDateSnapshot).IsRequired(false);
        builder.Property(log => log.ReadinessSummary).IsRequired().HasMaxLength(AccountingIntegrationAuditLog.ReadinessSummaryMaxLength);
        builder.Property(log => log.Reason).IsRequired(false).HasMaxLength(AccountingIntegrationAuditLog.ReasonMaxLength);
        builder.Property(log => log.PerformedAtUtc).IsRequired();
        builder.Property(log => log.PerformedByUserId).IsRequired().HasMaxLength(AccountingIntegrationAuditLog.UserIdMaxLength);

        builder.HasIndex(log => log.PerformedAtUtc)
            .IsDescending(true)
            .HasDatabaseName(AccountingModelConstants.IntegrationAuditDateIndex);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(log => log.PerformedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
