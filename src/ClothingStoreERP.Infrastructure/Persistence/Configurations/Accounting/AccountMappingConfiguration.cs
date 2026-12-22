using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal sealed class AccountMappingConfiguration : IEntityTypeConfiguration<AccountMapping>
{
    public void Configure(EntityTypeBuilder<AccountMapping> builder)
    {
        builder.ToTable(AccountingModelConstants.AccountMappingsTable);

        builder.HasKey(mapping => mapping.Id);
        builder.Property(mapping => mapping.Id).ValueGeneratedNever();

        builder.Property(mapping => mapping.MappingKey).IsRequired().HasMaxLength(AccountMapping.MappingKeyMaxLength);
        builder.Property<string>(AccountingModelConstants.NormalizedMappingKeyColumn)
            .IsRequired()
            .HasMaxLength(AccountMapping.MappingKeyMaxLength)
            .UseCollation(AccountingModelConstants.BinaryCollation);

        builder.Property(mapping => mapping.AccountId).IsRequired();
        builder.Property(mapping => mapping.Description).IsRequired().HasMaxLength(AccountMapping.DescriptionMaxLength);
        builder.Property(mapping => mapping.IsRequired).IsRequired();
        builder.Property(mapping => mapping.UpdatedAtUtc).IsRequired();
        builder.Property(mapping => mapping.UpdatedByUserId).IsRequired().HasMaxLength(AccountMapping.UserIdMaxLength);

        builder.Property<byte[]>(AccountingModelConstants.RowVersionColumn).IsRowVersion().IsConcurrencyToken();

        builder.HasIndex(AccountingModelConstants.NormalizedMappingKeyColumn)
            .IsUnique()
            .HasDatabaseName(AccountingModelConstants.AccountMappingKeyUniqueIndex);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(mapping => mapping.AccountId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(mapping => mapping.UpdatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
