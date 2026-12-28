using System.Reflection;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;
using ClothingStoreERP.Web.Controllers;
using ClothingStoreERP.Web.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class BrandCategorySoftDeleteTests
{
    [Fact]
    public async Task DeleteBrand_WhenUnused_SoftDeletesAndExcludesFromLists()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var brand = Brand.Create("Unused Brand");
        store.Brands.Add(brand);

        var result = await useCases.DeleteBrandAsync(brand.Id);

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.Single(store.Brands); // Not physically deleted
        Assert.True(brand.IsDeleted);
        Assert.NotNull(brand.DeletedAtUtc);

        var list = await useCases.ListBrandsAsync();
        Assert.Equal(CatalogOutcome.Succeeded, list.Outcome);
        Assert.Empty(list.Value!);

        Assert.Null(await store.GetBrandAsync(brand.Id, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteBrand_WhenReferencedByActiveProduct_ReturnsConflictAndKeepsBrand()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Shirts");
        var brand = Brand.Create("Active Brand");
        var product = Product.Create("Cotton Shirt", category, [ProductVariant.Create("SKU-1", 100m)], brand: brand);
        store.Categories.Add(category);
        store.Brands.Add(brand);
        store.Products.Add(product);

        var result = await useCases.DeleteBrandAsync(brand.Id);

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("BrandInUse", result.Errors![0].Code);
        Assert.False(brand.IsDeleted);
        Assert.Null(brand.DeletedAtUtc);
    }

    [Fact]
    public async Task DeleteBrand_WhenReferencedByInactiveProduct_ReturnsConflictAndKeepsBrand()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Shirts");
        var brand = Brand.Create("Inactive Ref Brand");
        var product = Product.Create("Archived Shirt", category, [ProductVariant.Create("SKU-2", 120m)], brand: brand);
        product.Deactivate();
        store.Categories.Add(category);
        store.Brands.Add(brand);
        store.Products.Add(product);

        var result = await useCases.DeleteBrandAsync(brand.Id);

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("BrandInUse", result.Errors![0].Code);
        Assert.False(brand.IsDeleted);
    }

    [Fact]
    public async Task DeleteCategory_WhenUnused_SoftDeletesAndExcludesFromLists()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Unused Category");
        store.Categories.Add(category);

        var result = await useCases.DeleteCategoryAsync(category.Id);

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.Single(store.Categories); // Not physically deleted
        Assert.True(category.IsDeleted);
        Assert.NotNull(category.DeletedAtUtc);

        var list = await useCases.ListCategoriesAsync();
        Assert.Equal(CatalogOutcome.Succeeded, list.Outcome);
        Assert.Empty(list.Value!);

        Assert.Null(await store.GetCategoryAsync(category.Id, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteCategory_WhenReferencedByActiveProduct_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Pants");
        var product = Product.Create("Denim Jeans", category, [ProductVariant.Create("SKU-3", 250m)]);
        store.Categories.Add(category);
        store.Products.Add(product);

        var result = await useCases.DeleteCategoryAsync(category.Id);

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("CategoryInUse", result.Errors![0].Code);
        Assert.False(category.IsDeleted);
    }

    [Fact]
    public async Task DeleteCategory_WhenReferencedByInactiveProduct_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Jackets");
        var product = Product.Create("Winter Jacket", category, [ProductVariant.Create("SKU-4", 500m)]);
        product.Deactivate();
        store.Categories.Add(category);
        store.Products.Add(product);

        var result = await useCases.DeleteCategoryAsync(category.Id);

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("CategoryInUse", result.Errors![0].Code);
        Assert.False(category.IsDeleted);
    }

    [Fact]
    public async Task DeleteCategory_WhenHasActiveSubcategory_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var parent = Category.Create("Men");
        var child = Category.Create("T-Shirts", parent);
        store.Categories.Add(parent);
        store.Categories.Add(child);

        var result = await useCases.DeleteCategoryAsync(parent.Id);

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("CategoryHasSubcategories", result.Errors![0].Code);
        Assert.False(parent.IsDeleted);
        Assert.False(child.IsDeleted);
    }

    [Fact]
    public async Task DeleteCategory_WhenOnlySoftDeletedSubcategoryExists_Succeeds()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var parent = Category.Create("Men");
        var child = Category.Create("Old Sub", parent);
        child.SoftDelete(DateTimeOffset.UtcNow);
        store.Categories.Add(parent);
        store.Categories.Add(child);

        var result = await useCases.DeleteCategoryAsync(parent.Id);

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.True(parent.IsDeleted);
        Assert.Equal(2, store.Categories.Count); // Both preserved physically
    }

    [Fact]
    public async Task DeleteBrand_WhenAlreadySoftDeleted_ReturnsNotFound()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var brand = Brand.Create("Deleted Brand");
        brand.SoftDelete(DateTimeOffset.UtcNow);
        store.Brands.Add(brand);

        var result = await useCases.DeleteBrandAsync(brand.Id);

        Assert.Equal(CatalogOutcome.NotFound, result.Outcome);
        Assert.Equal("BrandNotFound", result.Errors![0].Code);
    }

    [Fact]
    public async Task DeleteCategory_WhenAlreadySoftDeleted_ReturnsNotFound()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = Category.Create("Deleted Category");
        category.SoftDelete(DateTimeOffset.UtcNow);
        store.Categories.Add(category);

        var result = await useCases.DeleteCategoryAsync(category.Id);

        Assert.Equal(CatalogOutcome.NotFound, result.Outcome);
        Assert.Equal("CategoryNotFound", result.Errors![0].Code);
    }

    [Fact]
    public async Task CreateBrand_WithSameNameAsSoftDeletedBrand_SucceedsAndPreservesDeletedRecord()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var deletedBrand = Brand.Create("Nile Cotton");
        deletedBrand.SoftDelete(DateTimeOffset.UtcNow);
        store.Brands.Add(deletedBrand);

        var result = await useCases.CreateBrandAsync("nile cotton");

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.NotEqual(deletedBrand.Id, result.Value);
        Assert.Equal(2, store.Brands.Count);
        Assert.True(deletedBrand.IsDeleted);
        var activeList = await useCases.ListBrandsAsync();
        var activeBrand = Assert.Single(activeList.Value!);
        Assert.Equal(result.Value, activeBrand.Id);
    }

    [Fact]
    public async Task CreateBrand_DuplicateNameAmongActiveBrands_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var existingBrand = Brand.Create("Nile Cotton");
        store.Brands.Add(existingBrand);

        var result = await useCases.CreateBrandAsync("nile cotton");

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("BrandNameConflict", result.Errors![0].Code);
        Assert.Single(store.Brands);
    }

    [Fact]
    public async Task CreateCategory_WithSameNameAsSoftDeletedCategory_SucceedsAndPreservesDeletedRecord()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var deletedCategory = Category.Create("Summer Wear");
        deletedCategory.SoftDelete(DateTimeOffset.UtcNow);
        store.Categories.Add(deletedCategory);

        var result = await useCases.CreateCategoryAsync("summer wear");

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.NotEqual(deletedCategory.Id, result.Value);
        Assert.Equal(2, store.Categories.Count);
        Assert.True(deletedCategory.IsDeleted);
        var activeList = await useCases.ListCategoriesAsync();
        var activeCategory = Assert.Single(activeList.Value!);
        Assert.Equal(result.Value, activeCategory.Id);
    }

    [Fact]
    public async Task CreateCategory_DuplicateNameAmongActiveCategories_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var existingCategory = Category.Create("Summer Wear");
        store.Categories.Add(existingCategory);

        var result = await useCases.CreateCategoryAsync("summer wear");

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Equal("CategoryNameConflict", result.Errors![0].Code);
        Assert.Single(store.Categories);
    }

    [Fact]
    public async Task CreateCategory_SameNameUnderDifferentParents_Succeeds_AndSameParent_ReturnsConflict()
    {
        var store = new InMemoryCatalogStore();
        var useCases = new CatalogUseCases(store);
        var men = Category.Create("Men");
        var women = Category.Create("Women");
        store.Categories.Add(men);
        store.Categories.Add(women);

        var menPants = await useCases.CreateCategoryAsync("Pants", men.Id);
        var womenPants = await useCases.CreateCategoryAsync("Pants", women.Id);
        var duplicateMenPants = await useCases.CreateCategoryAsync("pants", men.Id);

        Assert.Equal(CatalogOutcome.Succeeded, menPants.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, womenPants.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, duplicateMenPants.Outcome);
        Assert.Equal("CategoryNameConflict", duplicateMenPants.Errors![0].Code);
    }

    [Fact]
    public void SoftDeleteActions_EnforceScreenPermissionPostAndAntiforgery()
    {
        var controllerType = typeof(CatalogController);
        var classAuthorize = controllerType.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(classAuthorize);

        foreach (var methodName in new[] { nameof(CatalogController.DeleteBrand), nameof(CatalogController.DeleteCategory) })
        {
            var method = controllerType.GetMethod(methodName);
            Assert.NotNull(method);
            Assert.NotNull(method.GetCustomAttribute<ClothingStoreERP.Web.Authentication.HasScreenPermissionAttribute>());
            Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
    }

    [Fact]
    public void DateDisplayFormat_FormatsOrdinaryDatesAndPreservesDateTime()
    {
        var date = new DateOnly(2026, 3, 7);
        Assert.Equal("07/03/2026", DateDisplayFormat.FormatDate(date));
        Assert.Equal(string.Empty, DateDisplayFormat.FormatDate((DateOnly?)null));

        var timestamp = new DateTimeOffset(2026, 3, 7, 14, 5, 9, TimeSpan.Zero);
        Assert.Equal("07/03/2026", DateDisplayFormat.FormatDate(timestamp));
        Assert.Equal("07/03/2026 14:05:09", DateDisplayFormat.FormatDateTime(timestamp));
    }

    private sealed class InMemoryCatalogStore : ICatalogStore
    {
        public List<Category> Categories { get; } = [];
        public List<Brand> Brands { get; } = [];
        public List<Product> Products { get; } = [];

        public Task<bool> SkuExistsAsync(string sku, Guid? excludingVariantId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingVariantId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> CategoryNameExistsAsync(string name, Guid? parentCategoryId, Guid? excludingCategoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Categories.Any(c => !c.IsDeleted
                && c.Parent?.Id == parentCategoryId
                && c.Id != excludingCategoryId
                && c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<bool> BrandNameExistsAsync(string name, Guid? excludingBrandId, CancellationToken cancellationToken) =>
            Task.FromResult(Brands.Any(b => !b.IsDeleted && b.Id != excludingBrandId && b.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.Any(p => p.CategoryId == categoryId));

        public Task<bool> CategoryHasSubcategoriesAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Categories.Any(c => !c.IsDeleted && c.Parent?.Id == categoryId));

        public Task<bool> BrandHasProductsAsync(Guid brandId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.Any(p => p.BrandId == brandId));

        public Task<Category?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Categories.SingleOrDefault(c => c.Id == categoryId && !c.IsDeleted));

        public Task<Brand?> GetBrandAsync(Guid brandId, CancellationToken cancellationToken) =>
            Task.FromResult(Brands.SingleOrDefault(b => b.Id == brandId && !b.IsDeleted));

        public Task<Product?> GetProductAsync(Guid productId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.SingleOrDefault(p => p.Id == productId));

        public Task<ProductVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
            Task.FromResult<ProductVariant?>(null);

        public Task<CatalogResult<CatalogProductResult>> GetProductDetailsAsync(Guid productId, CancellationToken cancellationToken) =>
            Task.FromResult(CatalogResult<CatalogProductResult>.NotFound("ProductNotFound"));

        public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantDetailsAsync(Guid productId, Guid variantId, CancellationToken cancellationToken) =>
            Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("VariantNotFound"));

        public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken)
        {
            IReadOnlyList<CatalogCategoryResult> items = Categories
                .Where(c => !c.IsDeleted)
                .Select(c => new CatalogCategoryResult(c.Id, c.Name, c.Parent?.Id, c.Parent?.Name))
                .ToList();
            return Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success(items));
        }

        public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken)
        {
            IReadOnlyList<CatalogBrandResult> items = Brands
                .Where(b => !b.IsDeleted)
                .Select(b => new CatalogBrandResult(b.Id, b.Name))
                .ToList();
            return Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success(items));
        }

        public Task<CatalogResult> CreateProductAsync(Product product, CancellationToken cancellationToken)
        {
            Products.Add(product);
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> CreateProductAsync(Product product, IReadOnlyList<ProductVariantUnit> baseUnits, CancellationToken cancellationToken)
        {
            Products.Add(product);
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveProductAsync(Product product, CancellationToken cancellationToken) =>
            Task.FromResult(CatalogResult.Success());

        public Task<CatalogResult> AddVariantWithBaseUnitAsync(Product product, ProductVariantUnit baseUnit, CancellationToken cancellationToken) =>
            Task.FromResult(CatalogResult.Success());

        public Task<CatalogResult> SaveCategoryAsync(Category category, CancellationToken cancellationToken)
        {
            if (!Categories.Contains(category))
            {
                Categories.Add(category);
            }
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveBrandAsync(Brand brand, CancellationToken cancellationToken)
        {
            if (!Brands.Contains(brand))
            {
                Brands.Add(brand);
            }
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Success([]));

        public Task<bool> VariantUnitBarcodeExistsAsync(string barcode, Guid? excludingVariantUnitId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> UnitOfMeasureNameExistsAsync(string name, Guid? excludingUnitId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> ProductVariantUnitExistsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsVariantUnitUsedInTransactionsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsUnitOfMeasureUsedAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<CatalogResult> DeleteUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
        public Task<UnitOfMeasure?> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult<UnitOfMeasure?>(null);
        public Task<ProductVariantUnit?> GetVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken) => Task.FromResult<ProductVariantUnit?>(null);
        public Task<ProductVariantUnit?> GetVariantUnitByVariantAndUnitAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult<ProductVariantUnit?>(null);
        public Task<IReadOnlyList<ProductVariantUnit>> GetVariantUnitsForUpdateAsync(Guid productVariantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ProductVariantUnit>>([]);
        public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive, CancellationToken cancellationToken) => Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success([]));
        public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive, CancellationToken cancellationToken) => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));
        public Task<CatalogResult> SaveUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
        public Task<CatalogResult> SaveVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
        public Task<CatalogResult> DeleteVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
    }
}
