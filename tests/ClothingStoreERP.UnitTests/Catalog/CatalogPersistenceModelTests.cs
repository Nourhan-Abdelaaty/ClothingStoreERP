using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Infrastructure;
using ClothingStoreERP.Infrastructure.Catalog;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class CatalogPersistenceModelTests
{
    private const string PlaceholderConnectionString =
        "Server=localhost;Database=ClothingStoreERP_ModelInspection_Unused;Trusted_Connection=True;";

    [Fact]
    public void AddInfrastructureRegistersCatalogServicesWithScopedLifetimeAndPreservesIdentity()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddInfrastructure(PlaceholderConnectionString);

        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(ICatalogStore)
            && descriptor.ImplementationType == typeof(CatalogStore)
            && descriptor.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(ICatalogUseCases)
            && descriptor.ImplementationType == typeof(CatalogUseCases)
            && descriptor.Lifetime == ServiceLifetime.Scoped);

        Assert.DoesNotContain(services, descriptor =>
            descriptor.ServiceType.Name.Contains("Repository", StringComparison.OrdinalIgnoreCase)
            || descriptor.ServiceType.Name.Contains("UnitOfWork", StringComparison.OrdinalIgnoreCase));

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICatalogStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ICatalogUseCases>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IInitialAdminSetupWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuthenticationWorkflow>());
    }

    [Fact]
    public void CatalogModelMapsOnlyApprovedConstraintsAndPreservesIdentitySchema()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var userEntity = model.FindEntityType(typeof(ApplicationUser));
        Assert.NotNull(userEntity);
        Assert.NotNull(userEntity.FindProperty(nameof(ApplicationUser.IsActive)));

        var categoryEntity = model.FindEntityType(typeof(Category));
        Assert.NotNull(categoryEntity);
        Assert.Equal("Categories", categoryEntity.GetTableName());
        Assert.Equal(ValueGenerated.Never, categoryEntity.FindProperty(nameof(Category.Id))!.ValueGenerated);
        var categoryName = categoryEntity.FindProperty(nameof(Category.Name))!;
        Assert.False(categoryName.IsNullable);
        var categoryIsDeleted = categoryEntity.FindProperty(nameof(Category.IsDeleted))!;
        Assert.False(categoryIsDeleted.IsNullable);
        Assert.Equal(false, categoryIsDeleted.GetDefaultValue());
        var categoryDeletedAt = categoryEntity.FindProperty(nameof(Category.DeletedAtUtc))!;
        Assert.True(categoryDeletedAt.IsNullable);
        var categoryNormalizedName = categoryEntity.FindProperty(CatalogModelConstants.NormalizedNameColumn)!;
        Assert.False(categoryNormalizedName.IsNullable);
        Assert.Null(categoryNormalizedName.GetComputedColumnSql());
        Assert.Equal(CatalogModelConstants.NormalizedComparisonCollation, categoryNormalizedName.GetCollation());
        Assert.Contains(categoryEntity.GetIndexes(), index =>
            index.IsUnique
            && index.GetDatabaseName() == CatalogModelConstants.CategoryNameUniqueIndex
            && index.GetFilter() == "[IsDeleted] = 0"
            && index.Properties.Select(property => property.Name).SequenceEqual(
                [CatalogModelConstants.ParentCategoryIdColumn, CatalogModelConstants.NormalizedNameColumn]));
        var parentFk = Assert.Single(categoryEntity.GetForeignKeys());
        Assert.True(!parentFk.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, parentFk.DeleteBehavior);

        var brandEntity = model.FindEntityType(typeof(Brand));
        Assert.NotNull(brandEntity);
        Assert.Equal("Brands", brandEntity.GetTableName());
        Assert.Equal(ValueGenerated.Never, brandEntity.FindProperty(nameof(Brand.Id))!.ValueGenerated);
        Assert.False(brandEntity.FindProperty(nameof(Brand.Name))!.IsNullable);
        var brandIsDeleted = brandEntity.FindProperty(nameof(Brand.IsDeleted))!;
        Assert.False(brandIsDeleted.IsNullable);
        Assert.Equal(false, brandIsDeleted.GetDefaultValue());
        var brandDeletedAt = brandEntity.FindProperty(nameof(Brand.DeletedAtUtc))!;
        Assert.True(brandDeletedAt.IsNullable);
        var brandNormalizedName = brandEntity.FindProperty(CatalogModelConstants.NormalizedNameColumn)!;
        Assert.False(brandNormalizedName.IsNullable);
        Assert.Null(brandNormalizedName.GetComputedColumnSql());
        Assert.Equal(CatalogModelConstants.NormalizedComparisonCollation, brandNormalizedName.GetCollation());
        Assert.Contains(brandEntity.GetIndexes(), index =>
            index.IsUnique
            && index.GetDatabaseName() == CatalogModelConstants.BrandNameUniqueIndex
            && index.GetFilter() == "[IsDeleted] = 0"
            && index.Properties.Single().Name == CatalogModelConstants.NormalizedNameColumn);

        var productEntity = model.FindEntityType(typeof(Product));
        Assert.NotNull(productEntity);
        Assert.Equal("Products", productEntity.GetTableName());
        Assert.Equal(ValueGenerated.Never, productEntity.FindProperty(nameof(Product.Id))!.ValueGenerated);
        Assert.False(productEntity.FindProperty(nameof(Product.Name))!.IsNullable);
        Assert.DoesNotContain(productEntity.GetIndexes(), index =>
            index.IsUnique && index.Properties.Any(property => property.Name == nameof(Product.Name)));
        var categoryFk = productEntity.GetForeignKeys().Single(fk => fk.PrincipalEntityType == categoryEntity);
        Assert.True(categoryFk.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, categoryFk.DeleteBehavior);
        Assert.Equal(CatalogModelConstants.CategoryIdColumn, categoryFk.Properties.Single().GetColumnName());
        var brandFk = productEntity.GetForeignKeys().Single(fk => fk.PrincipalEntityType == brandEntity);
        Assert.False(brandFk.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, brandFk.DeleteBehavior);
        Assert.Equal(CatalogModelConstants.BrandIdColumn, brandFk.Properties.Single().GetColumnName());

        var variantEntity = model.FindEntityType(typeof(ProductVariant));
        Assert.NotNull(variantEntity);
        Assert.Equal("ProductVariants", variantEntity.GetTableName());
        Assert.Equal(ValueGenerated.Never, variantEntity.FindProperty(nameof(ProductVariant.Id))!.ValueGenerated);
        Assert.False(variantEntity.FindProperty(nameof(ProductVariant.Sku))!.IsNullable);
        var normalizedSku = variantEntity.FindProperty(CatalogModelConstants.NormalizedSkuColumn)!;
        Assert.False(normalizedSku.IsNullable);
        Assert.Null(normalizedSku.GetComputedColumnSql());
        Assert.Equal(CatalogModelConstants.NormalizedComparisonCollation, normalizedSku.GetCollation());
        Assert.Contains(variantEntity.GetIndexes(), index =>
            index.IsUnique
            && index.GetDatabaseName() == CatalogModelConstants.VariantSkuUniqueIndex
            && index.Properties.Single().Name == CatalogModelConstants.NormalizedSkuColumn);

        var barcodeProperty = variantEntity.FindProperty(nameof(ProductVariant.Barcode))!;
        Assert.True(barcodeProperty.IsNullable);
        Assert.Contains(variantEntity.GetIndexes(), index =>
            index.IsUnique
            && index.GetDatabaseName() == CatalogModelConstants.VariantBarcodeUniqueIndex
            && index.GetFilter() == "[Barcode] IS NOT NULL"
            && index.Properties.Single().Name == nameof(ProductVariant.Barcode));

        var priceProperty = variantEntity.FindProperty(nameof(ProductVariant.SellingPrice))!;
        Assert.False(priceProperty.IsNullable);
        Assert.Equal(18, priceProperty.GetPrecision());
        Assert.Equal(2, priceProperty.GetScale());
        Assert.Contains(variantEntity.GetCheckConstraints(), check =>
            check.Name == CatalogModelConstants.SellingPriceNonNegativeCheckConstraint
            && check.Sql == "[SellingPrice] >= 0");

        Assert.True(variantEntity.FindProperty(nameof(ProductVariant.Size))!.IsNullable);
        Assert.True(variantEntity.FindProperty(nameof(ProductVariant.Color))!.IsNullable);
        Assert.DoesNotContain(variantEntity.GetIndexes(), index =>
            index.IsUnique && index.Properties.Any(property =>
                property.Name is nameof(ProductVariant.Size) or nameof(ProductVariant.Color)));

        var productFk = Assert.Single(variantEntity.GetForeignKeys());
        Assert.Equal(productEntity, productFk.PrincipalEntityType);
        Assert.True(productFk.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, productFk.DeleteBehavior);
    }

    [Fact]
    public void SqlErrorMapperTranslatesUniqueAndCheckConstraintsToApplicationOutcomes()
    {
        var skuConflict = CatalogStore.MapSqlError(2601, $"Cannot insert duplicate key row with unique index '{CatalogModelConstants.VariantSkuUniqueIndex}'.");
        var barcodeConflict = CatalogStore.MapSqlError(2601, $"Cannot insert duplicate key row with unique index '{CatalogModelConstants.VariantBarcodeUniqueIndex}'.");
        var categoryConflict = CatalogStore.MapSqlError(2627, $"Violation of UNIQUE KEY constraint '{CatalogModelConstants.CategoryNameUniqueIndex}'.");
        var brandConflict = CatalogStore.MapSqlError(2601, $"Cannot insert duplicate key row with unique index '{CatalogModelConstants.BrandNameUniqueIndex}'.");
        var priceValidation = CatalogStore.MapSqlError(547, $"The INSERT statement conflicted with the CHECK constraint \"{CatalogModelConstants.SellingPriceNonNegativeCheckConstraint}\".");
        var unrelatedConstraint = CatalogStore.MapSqlError(547, "The INSERT statement conflicted with the FOREIGN KEY constraint \"FK_Products_Categories_CategoryId\".");
        var genericConflict = CatalogStore.MapSqlError(2601, "Cannot insert duplicate key row with unique index 'IX_Other'.");
        var genericFailure = CatalogStore.MapSqlError(50000, "Unexpected persistence failure.");

        Assert.Equal(CatalogOutcome.Conflict, skuConflict.Outcome);
        Assert.Equal("SkuConflict", Assert.Single(skuConflict.Errors!).Code);

        Assert.Equal(CatalogOutcome.Conflict, barcodeConflict.Outcome);
        Assert.Equal("BarcodeConflict", Assert.Single(barcodeConflict.Errors!).Code);

        Assert.Equal(CatalogOutcome.Conflict, categoryConflict.Outcome);
        Assert.Equal("CategoryNameConflict", Assert.Single(categoryConflict.Errors!).Code);

        Assert.Equal(CatalogOutcome.Conflict, brandConflict.Outcome);
        Assert.Equal("BrandNameConflict", Assert.Single(brandConflict.Errors!).Code);

        Assert.Equal(CatalogOutcome.ValidationFailed, priceValidation.Outcome);
        Assert.Equal("InvalidSellingPrice", Assert.Single(priceValidation.Errors!).Code);

        Assert.Equal(CatalogOutcome.Failure, unrelatedConstraint.Outcome);
        Assert.Equal("CatalogPersistenceFailure", Assert.Single(unrelatedConstraint.Errors!).Code);

        Assert.Equal(CatalogOutcome.Conflict, genericConflict.Outcome);
        Assert.Equal("CatalogConflict", Assert.Single(genericConflict.Errors!).Code);

        Assert.Equal(CatalogOutcome.Failure, genericFailure.Outcome);
        Assert.Equal("CatalogPersistenceFailure", Assert.Single(genericFailure.Errors!).Code);
    }

    [Fact]
    public void ApplyCatalogNormalizedKeysSynchronizesCreateAndUpdatePathsForWhitespaceAndNonAscii()
    {
        using var context = CreateContext();

        var category = Category.Create("\t  Café   Wear\u00A0\n");
        var turkBrand = Brand.Create("\u00A0istanbul\t");
        var arabicBrand = Brand.Create("  قميص  ");
        var variant = ProductVariant.Create("\t  sku-café  \u00A0", 100m);
        var product = Product.Create("Shirt", category, [variant], null, turkBrand);

        context.Categories.Add(category);
        context.Brands.AddRange(turkBrand, arabicBrand);
        context.Products.Add(product);
        context.ApplyCatalogNormalizedKeys();

        Assert.Equal("CAFÉ   WEAR", context.Entry(category).Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue);
        Assert.Equal("ISTANBUL", context.Entry(turkBrand).Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue);
        Assert.Equal("قميص", context.Entry(arabicBrand).Property<string>(CatalogModelConstants.NormalizedNameColumn).CurrentValue);
        Assert.Equal("SKU-CAFÉ", context.Entry(variant).Property<string>(CatalogModelConstants.NormalizedSkuColumn).CurrentValue);

        // Simulate persisted entities reloaded and mutated on update paths.
        context.ChangeTracker.AcceptAllChanges();

        category.UpdateName("  Cafe   Wear  ");
        product.ChangeVariantSku(variant.Id, "\n sku-cafe \t");
        context.ApplyCatalogNormalizedKeys();

        var categoryNormalizedProp = context.Entry(category).Property<string>(CatalogModelConstants.NormalizedNameColumn);
        var variantNormalizedProp = context.Entry(variant).Property<string>(CatalogModelConstants.NormalizedSkuColumn);
        Assert.Equal("CAFE   WEAR", categoryNormalizedProp.CurrentValue);
        Assert.True(categoryNormalizedProp.IsModified);
        Assert.Equal("SKU-CAFE", variantNormalizedProp.CurrentValue);
        Assert.True(variantNormalizedProp.IsModified);
        Assert.NotEqual("CAFÉ   WEAR", categoryNormalizedProp.CurrentValue);
        Assert.NotEqual("SKU-CAFÉ", variantNormalizedProp.CurrentValue);

        // Unrelated field edit preserves normalized key without falsely flagging it modified.
        context.ChangeTracker.AcceptAllChanges();
        variant.ChangeSellingPrice(125m);
        context.ApplyCatalogNormalizedKeys();

        Assert.Equal("SKU-CAFE", variantNormalizedProp.CurrentValue);
        Assert.False(variantNormalizedProp.IsModified);
    }

    [Fact]
    public async Task SaveMethodsClearChangeTrackerOnCancellation()
    {
        using var context = CreateContext();
        var store = new CatalogStore(context, NullLogger<CatalogStore>.Instance);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var newCategory = Category.Create("New Category");
        var categoryResult = await store.SaveCategoryAsync(newCategory, cts.Token);
        Assert.Equal(CatalogOutcome.Cancelled, categoryResult.Outcome);
        Assert.Empty(context.ChangeTracker.Entries());

        var newBrand = Brand.Create("New Brand");
        var brandResult = await store.SaveBrandAsync(newBrand, cts.Token);
        Assert.Equal(CatalogOutcome.Cancelled, brandResult.Outcome);
        Assert.Empty(context.ChangeTracker.Entries());

        var trackedCategory = Category.Create("Tracked Category");
        var trackedVariant = ProductVariant.Create("SKU-1", 100m);
        var trackedProduct = Product.Create("Tracked Product", trackedCategory, [trackedVariant]);
        context.Attach(trackedProduct);
        trackedVariant.ChangeSellingPrice(150m);

        var productResult = await store.SaveProductAsync(trackedProduct, cts.Token);
        Assert.Equal(CatalogOutcome.Cancelled, productResult.Outcome);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(PlaceholderConnectionString)
            .Options;

        return new ApplicationDbContext(options);
    }
}
