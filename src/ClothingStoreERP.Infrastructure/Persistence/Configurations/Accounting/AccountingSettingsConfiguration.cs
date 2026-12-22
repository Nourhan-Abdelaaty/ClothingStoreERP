using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountingSettingsConfiguration : IEntityTypeConfiguration<AccountingSettings>
{
    public void Configure(EntityTypeBuilder<AccountingSettings> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountingSettingsTable, tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.SettingsSingletonCheckConstraint,
                "[Id] = 1");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.SettingsFiscalYearStartCheckConstraint,
                "[FiscalYearStartMonth] = 1");
            tableBuilder.HasCheckConstraint(
                AccountingModelConstants.SettingsCurrencyCheckConstraint,
                "[Currency] = N'EGP'");
        });

        builder.HasKey(settings => settings.Id);
        builder.Property(settings => settings.Id).ValueGeneratedNever();

        builder.Property(settings => settings.CutoverDate).IsRequired(false);
        builder.Property(settings => settings.FiscalYearStartMonth).IsRequired();
        builder.Property(settings => settings.Currency).IsRequired().HasMaxLength(AccountingSettings.CurrencyMaxLength);
        builder.Property(settings => settings.IsPurchasingIntegrationActive).IsRequired();
        builder.Property(settings => settings.IsSalesIntegrationActive).IsRequired();
        builder.Property(settings => settings.IsInventoryIntegrationActive).IsRequired();
        builder.Property(settings => settings.UpdatedAtUtc).IsRequired();
        builder.Property(settings => settings.UpdatedByUserId).IsRequired().HasMaxLength(AccountingSettings.UserIdMaxLength);

        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(settings => settings.UpdatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
