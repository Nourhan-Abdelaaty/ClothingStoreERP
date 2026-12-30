using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");

        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id).ValueGeneratedNever();

        builder.Property(product => product.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(product => product.Description)
            .IsRequired(false);

        builder.Property(product => product.ImagePath)
            .IsRequired(false)
            .HasMaxLength(Product.ImagePathMaxLength);

        builder.Property(product => product.IsActive)
            .IsRequired();

        builder.Ignore(product => product.CategoryId);
        builder.Ignore(product => product.BrandId);

        builder.Property<Guid>(CatalogModelConstants.CategoryIdProperty)
            .HasColumnName(CatalogModelConstants.CategoryIdColumn)
            .IsRequired();

        builder.Property<Guid?>(CatalogModelConstants.BrandIdProperty)
            .HasColumnName(CatalogModelConstants.BrandIdColumn)
            .IsRequired(false);

        builder.HasOne(product => product.Category)
            .WithMany(category => category.Products)
            .HasForeignKey(CatalogModelConstants.CategoryIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(product => product.Brand)
            .WithMany(brand => brand.Products)
            .HasForeignKey(CatalogModelConstants.BrandIdProperty)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(product => product.Variants)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
