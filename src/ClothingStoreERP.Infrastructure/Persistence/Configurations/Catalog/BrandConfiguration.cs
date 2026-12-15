using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.ToTable("Brands");

        builder.HasKey(brand => brand.Id);
        builder.Property(brand => brand.Id).ValueGeneratedNever();

        builder.Property(brand => brand.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property<string>(CatalogModelConstants.NormalizedNameColumn)
            .UseCollation(CatalogModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(200)
            .IsRequired();

        builder.HasIndex(CatalogModelConstants.NormalizedNameColumn)
            .IsUnique()
            .HasDatabaseName(CatalogModelConstants.BrandNameUniqueIndex);

        builder.Navigation(brand => brand.Products)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
