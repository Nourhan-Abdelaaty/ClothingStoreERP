using ClothingStoreERP.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable(CatalogModelConstants.UnitsOfMeasureTable);

        builder.HasKey(unit => unit.Id);
        builder.Property(unit => unit.Id).ValueGeneratedNever();

        builder.Property(unit => unit.Name)
            .IsRequired()
            .HasMaxLength(UnitOfMeasure.NameMaxLength);

        builder.Property<string>(CatalogModelConstants.NormalizedNameColumn)
            .UseCollation(CatalogModelConstants.NormalizedComparisonCollation)
            .HasMaxLength(UnitOfMeasure.NameMaxLength)
            .IsRequired();

        builder.HasIndex(CatalogModelConstants.NormalizedNameColumn)
            .IsUnique()
            .HasDatabaseName(CatalogModelConstants.UnitOfMeasureNameUniqueIndex);

        builder.Property(unit => unit.Symbol)
            .IsRequired(false)
            .HasMaxLength(UnitOfMeasure.SymbolMaxLength);

        builder.Property(unit => unit.AllowFractions)
            .IsRequired();

        builder.Property(unit => unit.IsActive)
            .IsRequired();
    }
}
