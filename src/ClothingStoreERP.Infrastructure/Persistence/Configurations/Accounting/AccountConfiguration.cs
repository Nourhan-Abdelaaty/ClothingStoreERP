using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountsTable);

        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id).ValueGeneratedNever();

        builder.Property(account => account.Code).IsRequired().HasMaxLength(Account.CodeMaxLength);
        builder.Property<string>(AccountingModelConstants.NormalizedCodeColumn)
            .IsRequired()
            .HasMaxLength(Account.CodeMaxLength)
            .UseCollation(AccountingModelConstants.BinaryCollation);

        builder.Property(account => account.NameEn).IsRequired().HasMaxLength(Account.NameMaxLength);
        builder.Property(account => account.NameAr).IsRequired().HasMaxLength(Account.NameMaxLength);
        builder.Property(account => account.ParentAccountId).IsRequired(false);
        builder.Property(account => account.AccountType).HasConversion<int>().IsRequired();
        builder.Property(account => account.NormalBalance).HasConversion<int>().IsRequired();
        builder.Property(account => account.IsPostable).IsRequired();
        builder.Property(account => account.IsSystemAccount).IsRequired();
        builder.Property(account => account.IsActive).IsRequired();
        builder.Property(account => account.Description).IsRequired(false).HasMaxLength(Account.DescriptionMaxLength);
        builder.Property(account => account.CreatedAtUtc).IsRequired();
        builder.Property(account => account.CreatedByUserId).IsRequired().HasMaxLength(Account.UserIdMaxLength);
        builder.Property(account => account.UpdatedAtUtc).IsRequired(false);
        builder.Property(account => account.UpdatedByUserId).IsRequired(false).HasMaxLength(Account.UserIdMaxLength);

        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.HasIndex(AccountingModelConstants.NormalizedCodeColumn)
            .IsUnique()
            .HasDatabaseName(AccountingModelConstants.AccountNormalizedCodeUniqueIndex);

        builder.HasIndex(account => account.ParentAccountId)
            .HasDatabaseName(AccountingModelConstants.AccountParentIndex);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(account => account.ParentAccountId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(account => account.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(account => account.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
