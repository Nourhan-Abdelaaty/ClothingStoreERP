using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");

        builder.HasKey(category => category.Id);
        builder.Property(category => category.Id).ValueGeneratedNever();

        builder.Property(category => category.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(category => category.IsDeleted)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(category => category.DeletedAtUtc)
            .IsRequired(false);

        builder.Property<string>(CatalogModelConstants.NormalizedNameColumn)
            .UseCollation(CatalogModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(200)
            .IsRequired();

        builder.HasOne(category => category.Parent)
            .WithMany(category => category.Children)
            .HasForeignKey(CatalogModelConstants.ParentCategoryIdColumn)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(CatalogModelConstants.ParentCategoryIdColumn, CatalogModelConstants.NormalizedNameColumn)
            .IsUnique()
            .HasDatabaseName(CatalogModelConstants.CategoryNameUniqueIndex)
            .HasFilter("[IsDeleted] = 0");

        builder.Navigation(category => category.Children)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(category => category.Products)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
