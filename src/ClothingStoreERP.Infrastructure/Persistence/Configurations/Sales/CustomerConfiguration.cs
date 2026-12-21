using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable(SalesModelConstants.CustomersTable, tableBuilder =>
            tableBuilder.HasCheckConstraint(
                SalesModelConstants.CustomerCreditLimitNonNegativeCheckConstraint,
                "[CreditLimit] >= 0"));

        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).ValueGeneratedNever();

        builder.Property(customer => customer.Name)
            .IsRequired()
            .HasMaxLength(Customer.NameMaxLength);

        builder.Property<string>(SalesModelConstants.NormalizedNameColumn)
            .UseCollation(SalesModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(Customer.NameMaxLength)
            .IsRequired();

        builder.HasIndex(SalesModelConstants.NormalizedNameColumn)
            .IsUnique()
            .HasDatabaseName(SalesModelConstants.CustomerNormalizedNameUniqueIndex);

        builder.Property(customer => customer.Phone).IsRequired(false).HasMaxLength(Customer.PhoneMaxLength);
        builder.Property(customer => customer.Email).IsRequired(false).HasMaxLength(Customer.EmailMaxLength);
        builder.Property(customer => customer.Address).IsRequired(false).HasMaxLength(Customer.AddressMaxLength);
        builder.Property(customer => customer.Notes).IsRequired(false).HasMaxLength(Customer.NotesMaxLength);

        builder.Property(customer => customer.CreditLimit)
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(customer => customer.IsActive).IsRequired();

        builder.Property(customer => customer.CreatedAtUtc).IsRequired();
        builder.Property(customer => customer.CreatedByUserId).IsRequired().HasMaxLength(Customer.UserIdMaxLength);
        builder.Property(customer => customer.UpdatedAtUtc).IsRequired(false);
        builder.Property(customer => customer.UpdatedByUserId).IsRequired(false).HasMaxLength(Customer.UserIdMaxLength);

        builder.Property<byte[]>(SalesModelConstants.RowVersionColumn)
            .IsRowVersion()
            .IsRequired();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(customer => customer.CreatedByUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(customer => customer.UpdatedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
