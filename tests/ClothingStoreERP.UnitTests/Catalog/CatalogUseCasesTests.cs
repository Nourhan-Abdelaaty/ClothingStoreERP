using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Domain.Catalog;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class CatalogUseCasesTests
{
    [Fact]
    public async Task CreateProductGeneratesSkuInApprovedFormatAndPersistsAtomically()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var result = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt",
            category.Id,
            null,
            null,
            [new CreateVariantInput(null, 100m, null, "M", "Blue", BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        var product = Assert.Single(store.Products);
        var variant = Assert.Single(product.Variants);
        Assert.Matches("^[A-HJ-NP-Z2-9]{6}$", variant.Sku);
    }

    [Fact]
    public async Task CreateProductTrimsManualSkuAndRejectsCatalogConflict()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        store.ExistingSkus.Add("ABC-123");
        var result = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("  abc-123  ", 100m, BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.Conflict, result.Outcome);
        Assert.Empty(store.Products);
    }

    [Fact]
    public async Task CreateProductAllowsDifferentVariantsWithDuplicateSizeAndColor()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var result = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [
                new CreateVariantInput("SKU-001", 100m, null, "M", "Blue", BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("SKU-002", 110m, null, "M", "Blue", BaseUnitId: store.DefaultBaseUnitId)
            ]));

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, store.Products.Single().Variants.Count);
    }

    [Fact]
    public async Task CreateProductRejectsNegativeAndMoreThanTwoDecimalPrices()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var negative = await useCases.CreateProductAsync(new CreateProductInput(
            "Negative", category.Id, null, null,
            [new CreateVariantInput("SKU-NEG", -0.01m, BaseUnitId: store.DefaultBaseUnitId)]));
        var precision = await useCases.CreateProductAsync(new CreateProductInput(
            "Precision", category.Id, null, null,
            [new CreateVariantInput("SKU-PREC", 10.001m, BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.ValidationFailed, negative.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, precision.Outcome);
        Assert.Empty(store.Products);
    }

    [Fact]
    public async Task CreateProductRejectsBarcodeConflictAndDuplicateInitialBarcode()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        store.ExistingBarcodes.Add("BAR-1");

        var conflict = await useCases.CreateProductAsync(new CreateProductInput(
            "One", category.Id, null, null,
            [new CreateVariantInput("SKU-1", 100m, "BAR-1", BaseUnitId: store.DefaultBaseUnitId)]));

        var duplicate = await useCases.CreateProductAsync(new CreateProductInput(
            "Two", category.Id, null, null,
            [
                new CreateVariantInput("SKU-2", 100m, "BAR-2", BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("SKU-3", 100m, "BAR-2", BaseUnitId: store.DefaultBaseUnitId)
            ]));

        Assert.Equal(CatalogOutcome.Conflict, conflict.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, duplicate.Outcome);
        Assert.Empty(store.Products);
    }

    [Fact]
    public async Task PersistenceFailureDoesNotReportSuccessOrPersistStandaloneProduct()
    {
        var store = new FakeCatalogStore { NextCreateFailure = true };
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var result = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-001", 100m, BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.Failure, result.Outcome);
        Assert.Empty(store.Products);
    }

    [Fact]
    public async Task CategoryAndBrandNamesAreSeparatedAndValidated()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);

        var categoryOne = await useCases.CreateCategoryAsync("  Clothing  ");
        var categoryConflict = await useCases.CreateCategoryAsync("clothing");
        var brand = await useCases.CreateBrandAsync("Clothing");
        var brandConflict = await useCases.CreateBrandAsync(" clothing ");
        var blankCategory = await useCases.CreateCategoryAsync("   ");

        Assert.Equal(CatalogOutcome.Succeeded, categoryOne.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, categoryConflict.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, brand.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, brandConflict.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, blankCategory.Outcome);
    }

    [Fact]
    public async Task ProductAndVariantStatusesRemainIndependent()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var created = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        var product = store.Products.Single();
        var variant = product.Variants.Single();

        await useCases.DeactivateProductAsync(created.Value!);
        Assert.False(product.IsActive);
        Assert.True(variant.IsActive);

        await useCases.DeactivateVariantAsync(product.Id, variant.Id);
        Assert.False(product.IsActive);
        Assert.False(variant.IsActive);

        await useCases.ActivateProductAsync(product.Id);
        Assert.True(product.IsActive);
        Assert.False(variant.IsActive);
    }

    [Fact]
    public async Task VariantBarcodeCanBeReplacedAndRemoved()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        var product = store.Products.Single();
        var variant = product.Variants.Single();

        var replace = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            product.Id, variant.Id, "SKU-1", 100m, "BAR-1", "M", "Blue"));
        Assert.Equal(CatalogOutcome.Succeeded, replace.Outcome);
        Assert.Equal("BAR-1", variant.Barcode);

        var remove = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            product.Id, variant.Id, "SKU-1", 100m, null, "M", "Blue"));
        Assert.Equal(CatalogOutcome.Succeeded, remove.Outcome);
        Assert.Null(variant.Barcode);
    }

    [Fact]
    public async Task SearchPassesIncludeInactiveAndSelectedFiltersToStore()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var brandId = (await useCases.CreateBrandAsync("Example Brand")).Value;

        await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt",
            category.Id,
            "Cotton",
            brandId,
            [
                new CreateVariantInput("SKU-1", 100m, "BAR-1", "M", "Blue", BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("SKU-2", 120m, null, "L", "Red", BaseUnitId: store.DefaultBaseUnitId)
            ]));

        var criteria = new CatalogSearchCriteria(
            "T-", "Cotton", "M", "Blue", "  SKU-1  ", "BAR-1", category.Id, brandId, true);

        var result = await useCases.SearchAsync(criteria);

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        Assert.NotNull(store.LastSearchCriteria);
        Assert.Equal("SKU-1", store.LastSearchCriteria!.Sku);
        Assert.True(store.LastSearchCriteria.IncludeInactive);
        Assert.Equal(category.Id, store.LastSearchCriteria.CategoryId);
        Assert.Equal(brandId, store.LastSearchCriteria.BrandId);

        var productResult = Assert.Single(result.Value!);
        Assert.Equal("T-Shirt", productResult.Name);
        Assert.Equal("Cotton", productResult.Description);
        Assert.Equal(category.Id, productResult.CategoryId);
        Assert.Equal("Clothing", productResult.CategoryName);
        Assert.Equal(brandId, productResult.BrandId);
        Assert.Equal("Example Brand", productResult.BrandName);
        Assert.True(productResult.IsActive);

        var variantResult = Assert.Single(productResult.Variants);
        Assert.Equal("SKU-1", variantResult.Sku);
        Assert.Equal(100m, variantResult.SellingPrice);
        Assert.Equal("BAR-1", variantResult.Barcode);
        Assert.Equal("M", variantResult.Size);
        Assert.Equal("Blue", variantResult.Color);
        Assert.True(variantResult.IsActive);
    }

    [Fact]
    public async Task SearchDefaultsToActiveOnlyAndSurfacesStoreFailure()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var activeProduct = (await useCases.CreateProductAsync(new CreateProductInput(
            "Active Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-ACT", 100m, BaseUnitId: store.DefaultBaseUnitId)]))).Value;
        var inactiveProduct = (await useCases.CreateProductAsync(new CreateProductInput(
            "Inactive Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-INACT", 100m, BaseUnitId: store.DefaultBaseUnitId)]))).Value;
        await useCases.DeactivateProductAsync(inactiveProduct);

        var defaultResult = await useCases.SearchAsync(new CatalogSearchCriteria(
            "Shirt", null, null, null, null, null, null, null));

        Assert.Equal(CatalogOutcome.Succeeded, defaultResult.Outcome);
        Assert.False(store.LastSearchCriteria!.IncludeInactive);
        var onlyActive = Assert.Single(defaultResult.Value!);
        Assert.Equal(activeProduct, onlyActive.Id);

        store.NextSearchFailure = true;
        var failedResult = await useCases.SearchAsync(new CatalogSearchCriteria(
            null, null, null, null, null, null, null, null));

        Assert.Equal(CatalogOutcome.Failure, failedResult.Outcome);
        Assert.Null(failedResult.Value);
    }

    [Fact]
    public async Task CreateProductValidatesRequiredFieldsOptionalBrandAndZeroPrice()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var brandId = (await useCases.CreateBrandAsync("Example Brand")).Value;

        var blankName = await useCases.CreateProductAsync(new CreateProductInput(
            "   ", category.Id, null, null, [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        var emptyVariants = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", category.Id, null, null, []));
        var duplicateInitialSkus = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", category.Id, null, null,
            [
                new CreateVariantInput("SKU-DUP", 100m, BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("  sku-dup  ", 120m, BaseUnitId: store.DefaultBaseUnitId)
            ]));
        var missingCategory = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", Guid.NewGuid(), null, null, [new CreateVariantInput("SKU-2", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        var missingBrand = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", category.Id, null, Guid.NewGuid(), [new CreateVariantInput("SKU-3", 100m, BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.ValidationFailed, blankName.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, emptyVariants.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, duplicateInitialSkus.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, missingCategory.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, missingBrand.Outcome);
        Assert.Empty(store.Products);

        var createdWithZeroPriceAndBrand = await useCases.CreateProductAsync(new CreateProductInput(
            "Promo Item", category.Id, "Free sample", brandId,
            [new CreateVariantInput("SKU-FREE", 0m, BaseUnitId: store.DefaultBaseUnitId)]));

        Assert.Equal(CatalogOutcome.Succeeded, createdWithZeroPriceAndBrand.Outcome);
        var saved = Assert.Single(store.Products);
        Assert.Equal(brandId, saved.BrandId);
        Assert.Equal(0m, Assert.Single(saved.Variants).SellingPrice);
    }

    [Fact]
    public async Task UpdateProductUpdatesFieldsClearsBrandAndValidatesInputs()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var initialCategory = await CreateCategoryAsync(useCases, store, "Clothing");
        var targetCategory = await CreateCategoryAsync(useCases, store, "Outerwear");
        var brandId = (await useCases.CreateBrandAsync("Example Brand")).Value;

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "Jacket", initialCategory.Id, "Light", brandId,
            [new CreateVariantInput("SKU-JKT", 250m, BaseUnitId: store.DefaultBaseUnitId)]))).Value;

        var updated = await useCases.UpdateProductAsync(new UpdateProductInput(
            productId, "Winter Jacket", targetCategory.Id, "Heavy", null));

        Assert.Equal(CatalogOutcome.Succeeded, updated.Outcome);
        var product = store.Products.Single();
        Assert.Equal("Winter Jacket", product.Name);
        Assert.Equal("Heavy", product.Description);
        Assert.Equal(targetCategory.Id, product.CategoryId);
        Assert.Null(product.BrandId);

        var notFound = await useCases.UpdateProductAsync(new UpdateProductInput(
            Guid.NewGuid(), "Name", targetCategory.Id, null, null));
        var blankName = await useCases.UpdateProductAsync(new UpdateProductInput(
            productId, " ", targetCategory.Id, null, null));
        var missingCategory = await useCases.UpdateProductAsync(new UpdateProductInput(
            productId, "Winter Jacket", Guid.NewGuid(), null, null));
        var missingBrand = await useCases.UpdateProductAsync(new UpdateProductInput(
            productId, "Winter Jacket", targetCategory.Id, null, Guid.NewGuid()));

        Assert.Equal(CatalogOutcome.NotFound, notFound.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, blankName.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, missingCategory.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, missingBrand.Outcome);
    }

    [Fact]
    public async Task AddVariantSupportsGeneratedAndManualSkusAndValidatesRules()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var missingProduct = await useCases.AddVariantAsync(
            Guid.NewGuid(), new CreateVariantInput(null, 100m, BaseUnitId: store.DefaultBaseUnitId));
        Assert.Equal(CatalogOutcome.NotFound, missingProduct.Outcome);

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-BASE", 100m, "BAR-BASE", BaseUnitId: store.DefaultBaseUnitId)]))).Value;

        var autoGenerated = await useCases.AddVariantAsync(
            productId, new CreateVariantInput(null, 110m, null, "L", "Black", BaseUnitId: store.DefaultBaseUnitId));
        var manualTrimmed = await useCases.AddVariantAsync(
            productId, new CreateVariantInput("  SKU-MAN  ", 120m, "BAR-MAN", "XL", "White", BaseUnitId: store.DefaultBaseUnitId));

        Assert.Equal(CatalogOutcome.Succeeded, autoGenerated.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, manualTrimmed.Outcome);

        var product = store.Products.Single();
        var generatedVariant = product.Variants.Single(v => v.Id == autoGenerated.Value);
        var manualVariant = product.Variants.Single(v => v.Id == manualTrimmed.Value);
        Assert.Matches("^[A-HJ-NP-Z2-9]{6}$", generatedVariant.Sku);
        Assert.Equal("SKU-MAN", manualVariant.Sku);

        var skuConflict = await useCases.AddVariantAsync(
            productId, new CreateVariantInput(" sku-base ", 130m, BaseUnitId: store.DefaultBaseUnitId));
        var barcodeConflict = await useCases.AddVariantAsync(
            productId, new CreateVariantInput("SKU-NEW", 130m, "BAR-BASE", BaseUnitId: store.DefaultBaseUnitId));
        var invalidPrice = await useCases.AddVariantAsync(
            productId, new CreateVariantInput("SKU-BADP", -5m, BaseUnitId: store.DefaultBaseUnitId));

        Assert.Equal(CatalogOutcome.Conflict, skuConflict.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, barcodeConflict.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, invalidPrice.Outcome);
        Assert.Equal(3, product.Variants.Count);
    }

    [Fact]
    public async Task UpdateVariantValidatesSkuConflictsPriceBarcodeAndUpdatesFixedFields()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [
                new CreateVariantInput("SKU-1", 100m, "BAR-1", "S", "Red", BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("SKU-2", 120m, "BAR-2", "M", "Blue", BaseUnitId: store.DefaultBaseUnitId)
            ]))).Value;
        var product = store.Products.Single();
        var variant1 = product.Variants.Single(v => v.Sku == "SKU-1");

        var blankSku = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant1.Id, "   ", 100m, "BAR-1", "S", "Red"));
        var skuConflict = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant1.Id, "  sku-2  ", 100m, "BAR-1", "S", "Red"));
        var barcodeConflict = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant1.Id, "SKU-1", 100m, "BAR-2", "S", "Red"));
        var invalidPrice = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant1.Id, "SKU-1", 10.123m, "BAR-1", "S", "Red"));

        Assert.Equal(CatalogOutcome.ValidationFailed, blankSku.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, skuConflict.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, barcodeConflict.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, invalidPrice.Outcome);

        var updated = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant1.Id, "  SKU-1-REV  ", 149.95m, "BAR-1-REV", "L", "Green"));

        Assert.Equal(CatalogOutcome.Succeeded, updated.Outcome);
        Assert.Equal("SKU-1-REV", variant1.Sku);
        Assert.Equal(149.95m, variant1.SellingPrice);
        Assert.Equal("BAR-1-REV", variant1.Barcode);
        Assert.Equal("L", variant1.Size);
        Assert.Equal("Green", variant1.Color);
    }

    [Fact]
    public async Task CategorySupportsParentAssignmentNameEditListingAndBrandValidation()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);

        var parentId = (await useCases.CreateCategoryAsync("Clothing")).Value;
        var childResult = await useCases.CreateCategoryAsync("  Shirts  ", parentId);
        var missingParent = await useCases.CreateCategoryAsync("Orphan", Guid.NewGuid());
        var blankBrand = await useCases.CreateBrandAsync("   ");

        Assert.Equal(CatalogOutcome.Succeeded, childResult.Outcome);
        Assert.Equal(CatalogOutcome.NotFound, missingParent.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, blankBrand.Outcome);

        var child = store.Categories.Single(c => c.Id == childResult.Value);
        Assert.Equal(parentId, child.Parent?.Id);

        var siblingResult = await useCases.CreateCategoryAsync("  Jackets  ", parentId);
        Assert.Equal(CatalogOutcome.Succeeded, siblingResult.Outcome);

        var renameSameAsParent = await useCases.UpdateCategoryNameAsync(child.Id, "clothing");
        var renameConflict = await useCases.UpdateCategoryNameAsync(child.Id, "jackets");
        var renameBlank = await useCases.UpdateCategoryNameAsync(child.Id, "  ");
        var renameMissing = await useCases.UpdateCategoryNameAsync(Guid.NewGuid(), "New Name");
        var renameSameCase = await useCases.UpdateCategoryNameAsync(child.Id, "  CLOTHING  ");
        var renameSuccess = await useCases.UpdateCategoryNameAsync(child.Id, "  Dress   Shirts  ");

        Assert.Equal(CatalogOutcome.Succeeded, renameSameAsParent.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, renameConflict.Outcome);
        Assert.Equal(CatalogOutcome.ValidationFailed, renameBlank.Outcome);
        Assert.Equal(CatalogOutcome.NotFound, renameMissing.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, renameSameCase.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, renameSuccess.Outcome);
        Assert.Equal("Dress   Shirts", child.Name);

        await useCases.CreateBrandAsync("  Example  Brand  ");

        var categories = await useCases.ListCategoriesAsync();
        var brands = await useCases.ListBrandsAsync();

        Assert.Equal(CatalogOutcome.Succeeded, categories.Outcome);
        Assert.Equal(3, categories.Value!.Count);
        var listedChild = categories.Value.Single(c => c.Id == child.Id);
        Assert.Equal("Dress   Shirts", listedChild.Name);
        Assert.Equal(parentId, listedChild.ParentCategoryId);
        Assert.Equal("Clothing", listedChild.ParentCategoryName);

        Assert.Equal(CatalogOutcome.Succeeded, brands.Outcome);
        var listedBrand = Assert.Single(brands.Value!);
        Assert.Equal("Example  Brand", listedBrand.Name);
    }

    [Fact]
    public async Task BrandUpdateNameValidatesUniquenessWhitespaceMissingAndNamespaceSeparation()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);

        await useCases.CreateCategoryAsync("Shared Name");
        var firstBrandId = (await useCases.CreateBrandAsync("  Alpha Brand  ")).Value;
        var secondBrandId = (await useCases.CreateBrandAsync("Beta Brand")).Value;
        var firstBrand = store.Brands.Single(b => b.Id == firstBrandId);

        var blank = await useCases.UpdateBrandNameAsync(firstBrandId, "   ");
        var missing = await useCases.UpdateBrandNameAsync(Guid.NewGuid(), "New Name");
        var duplicateOther = await useCases.UpdateBrandNameAsync(firstBrandId, "  beta brand  ");
        var sameNameDifferentCase = await useCases.UpdateBrandNameAsync(firstBrandId, "  ALPHA BRAND  ");
        var matchesCategoryName = await useCases.UpdateBrandNameAsync(firstBrandId, "shared name");
        var renamedWithInternalSpaces = await useCases.UpdateBrandNameAsync(firstBrandId, "  Alpha   New  ");

        Assert.Equal(CatalogOutcome.ValidationFailed, blank.Outcome);
        Assert.Equal(CatalogOutcome.NotFound, missing.Outcome);
        Assert.Equal(CatalogOutcome.Conflict, duplicateOther.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, sameNameDifferentCase.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, matchesCategoryName.Outcome);
        Assert.Equal(CatalogOutcome.Succeeded, renamedWithInternalSpaces.Outcome);
        Assert.Equal(firstBrandId, firstBrand.Id);
        Assert.Equal("Alpha   New", firstBrand.Name);
        Assert.Equal("Beta Brand", store.Brands.Single(b => b.Id == secondBrandId).Name);

        store.NextSaveBrandResult = CatalogResult.Conflict("BrandNameConflict", "name", "Concurrent conflict");
        var storeConflict = await useCases.UpdateBrandNameAsync(firstBrandId, "Gamma");
        Assert.Equal(CatalogOutcome.Conflict, storeConflict.Outcome);

        store.NextSaveBrandResult = new CatalogResult(CatalogOutcome.Cancelled);
        var storeCancelled = await useCases.UpdateBrandNameAsync(firstBrandId, "Delta");
        Assert.Equal(CatalogOutcome.Cancelled, storeCancelled.Outcome);
    }

    [Fact]
    public async Task GetProductAndGetVariantReturnMaterializedDetailsAndNotFound()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var brandId = (await useCases.CreateBrandAsync("Example Brand")).Value;

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "Polo", category.Id, "Pique", brandId,
            [new CreateVariantInput("SKU-POLO", 180m, "BAR-POLO", "M", "Navy", BaseUnitId: store.DefaultBaseUnitId)]))).Value;
        var variantId = store.Products.Single().Variants.Single().Id;

        var productDetails = await useCases.GetProductAsync(productId);
        var variantDetails = await useCases.GetVariantAsync(productId, variantId);
        var missingProduct = await useCases.GetProductAsync(Guid.NewGuid());
        var missingVariant = await useCases.GetVariantAsync(productId, Guid.NewGuid());

        Assert.Equal(CatalogOutcome.Succeeded, productDetails.Outcome);
        Assert.Equal("Polo", productDetails.Value!.Name);
        Assert.Equal("Example Brand", productDetails.Value.BrandName);
        Assert.Single(productDetails.Value.Variants);

        Assert.Equal(CatalogOutcome.Succeeded, variantDetails.Outcome);
        Assert.Equal(productId, variantDetails.Value!.ProductId);
        Assert.Equal("Polo", variantDetails.Value.ProductName);
        Assert.True(variantDetails.Value.ProductIsActive);
        Assert.Equal("SKU-POLO", variantDetails.Value.Sku);

        Assert.Equal(CatalogOutcome.NotFound, missingProduct.Outcome);
        Assert.Equal(CatalogOutcome.NotFound, missingVariant.Outcome);
    }

    [Fact]
    public async Task PersistenceOutcomesConflictValidationAndCancelledArePreserved()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        store.NextCreateResult = CatalogResult.Conflict("SkuConflict", "Sku", "Concurrent conflict");
        var createConflict = await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null, [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        Assert.Equal(CatalogOutcome.Conflict, createConflict.Outcome);
        Assert.Equal("SkuConflict", Assert.Single(createConflict.Errors!).Code);

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null, [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]))).Value;

        store.NextSaveProductResult = CatalogResult.Validation(new CatalogError("Invalid", "Sku", "Store validation"));
        var addVariantValidation = await useCases.AddVariantAsync(productId, new CreateVariantInput("SKU-2", 100m, BaseUnitId: store.DefaultBaseUnitId));
        Assert.Equal(CatalogOutcome.ValidationFailed, addVariantValidation.Outcome);

        store.NextSaveCategoryResult = new CatalogResult(CatalogOutcome.Cancelled);
        var categoryCancelled = await useCases.CreateCategoryAsync("Shoes");
        Assert.Equal(CatalogOutcome.Cancelled, categoryCancelled.Outcome);

        store.NextSaveBrandResult = CatalogResult.Conflict("BrandNameConflict", "name", "Concurrent conflict");
        var brandConflict = await useCases.CreateBrandAsync("Nike");
        Assert.Equal(CatalogOutcome.Conflict, brandConflict.Outcome);
    }

    [Fact]
    public async Task MissingProductAndVariantReturnNotFound()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);

        var productResult = await useCases.ActivateProductAsync(Guid.NewGuid());
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-1", 100m, BaseUnitId: store.DefaultBaseUnitId)]));

        var variantResult = await useCases.ActivateVariantAsync(store.Products.Single().Id, Guid.NewGuid());

        Assert.Equal(CatalogOutcome.NotFound, productResult.Outcome);
        Assert.Equal(CatalogOutcome.NotFound, variantResult.Outcome);
    }

    [Fact]
    public async Task AutoGeneratedSkusAreSixCharUniqueAlphanumericCodes()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var result = await useCases.CreateProductAsync(new CreateProductInput(
            "Jacket",
            category.Id,
            null,
            null,
            [
                new CreateVariantInput(null, 200m, null, "M", "Black", BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("   ", 220m, null, "L", "Navy", BaseUnitId: store.DefaultBaseUnitId)
            ]));

        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        var variants = store.Products.Single().Variants.ToList();
        Assert.Equal(2, variants.Count);
        Assert.NotEqual(variants[0].Sku, variants[1].Sku);
        foreach (var variant in variants)
        {
            Assert.Equal(6, variant.Sku.Length);
            Assert.Matches("^[A-HJ-NP-Z2-9]{6}$", variant.Sku);
        }
    }

    [Fact]
    public async Task CancellationIsReturnedAsCancelled()
    {
        var store = new FakeCatalogStore { CancelNextSearch = true };
        var useCases = new CatalogUseCases(store);

        var criteria = new CatalogSearchCriteria(null, null, null, null, null, null, null, null, false);
        var result = await useCases.SearchAsync(criteria, new CancellationToken(true));

        Assert.Equal(CatalogOutcome.Cancelled, result.Outcome);
    }

    [Fact]
    public async Task CreateProductAndAddVariantAssignDistinctBaseUnitsAndRejectMissingOrInactiveUnits()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var piece = UnitOfMeasure.Create("Piece", "pc");
        var box = UnitOfMeasure.Create("Box", "bx");
        var inactive = UnitOfMeasure.Create("Old", "old");
        inactive.Deactivate();
        store.Units.AddRange([piece, box, inactive]);

        var invalidCreate = await useCases.CreateProductAsync(new CreateProductInput(
            "Jacket",
            category.Id,
            null,
            null,
            [new CreateVariantInput("SKU-BAD", 100m, BaseUnitId: inactive.Id)]));
        Assert.Equal(CatalogOutcome.ValidationFailed, invalidCreate.Outcome);
        Assert.Empty(store.Products);
        Assert.Empty(store.VariantUnits);

        var created = await useCases.CreateProductAsync(new CreateProductInput(
            "Jacket",
            category.Id,
            null,
            null,
            [
                new CreateVariantInput("SKU-P", 100m, BaseUnitId: piece.Id),
                new CreateVariantInput("SKU-B", 500m, BaseUnitId: box.Id)
            ]));
        Assert.Equal(CatalogOutcome.Succeeded, created.Outcome);
        var product = store.Products.Single();
        var variantP = product.Variants.Single(v => v.Sku == "SKU-P");
        var variantB = product.Variants.Single(v => v.Sku == "SKU-B");
        var unitP = store.VariantUnits.Single(u => u.ProductVariantId == variantP.Id);
        var unitB = store.VariantUnits.Single(u => u.ProductVariantId == variantB.Id);
        Assert.Equal(piece.Id, unitP.UnitOfMeasureId);
        Assert.True(unitP.IsBaseUnit && unitP.IsDefaultSalesUnit && unitP.IsDefaultPurchaseUnit);
        Assert.Equal(1m, unitP.ConversionFactor);
        Assert.Equal(100m, unitP.SellingPrice);
        Assert.Equal(box.Id, unitB.UnitOfMeasureId);
        Assert.True(unitB.IsBaseUnit && unitB.IsDefaultSalesUnit && unitB.IsDefaultPurchaseUnit);
        Assert.Equal(500m, unitB.SellingPrice);

        var invalidAdd = await useCases.AddVariantAsync(
            product.Id,
            new CreateVariantInput("SKU-X", 120m, BaseUnitId: Guid.NewGuid()));
        Assert.Equal(CatalogOutcome.ValidationFailed, invalidAdd.Outcome);

        var added = await useCases.AddVariantAsync(
            product.Id,
            new CreateVariantInput("SKU-NEW", 150m, BaseUnitId: piece.Id));
        Assert.Equal(CatalogOutcome.Succeeded, added.Outcome);
        var addedUnit = store.VariantUnits.Single(u => u.ProductVariantId == added.Value);
        Assert.Equal(piece.Id, addedUnit.UnitOfMeasureId);
        Assert.True(addedUnit.IsBaseUnit && addedUnit.IsDefaultSalesUnit && addedUnit.IsDefaultPurchaseUnit);
        Assert.Equal(1m, addedUnit.ConversionFactor);
        Assert.Equal(150m, addedUnit.SellingPrice);
    }

    [Fact]
    public async Task VariantAndBaseUnitSellingPricesStaySynchronizedBidirectionally()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var unit = UnitOfMeasure.Create("Piece", "pc");
        store.Units.Add(unit);

        var productId = (await useCases.CreateProductAsync(new CreateProductInput(
            "T-Shirt", category.Id, null, null,
            [new CreateVariantInput("SKU-SYNC", 100m, BaseUnitId: unit.Id)]))).Value;
        var variant = store.Products.Single().Variants.Single();
        var baseUnit = store.VariantUnits.Single(u => u.ProductVariantId == variant.Id && u.IsBaseUnit);

        var updateVariant = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            productId, variant.Id, "SKU-SYNC", 145.50m, null, null, null));
        Assert.Equal(CatalogOutcome.Succeeded, updateVariant.Outcome);
        Assert.Equal(145.50m, variant.SellingPrice);
        Assert.Equal(145.50m, baseUnit.SellingPrice);

        var updateBaseUnit = await useCases.UpdateVariantUnitAsync(new UpdateProductVariantUnitInput(
            baseUnit.Id, 1m, 199.00m, null, true, true));
        Assert.Equal(CatalogOutcome.Succeeded, updateBaseUnit.Outcome);
        Assert.Equal(199.00m, baseUnit.SellingPrice);
        Assert.Equal(199.00m, variant.SellingPrice);
        Assert.True(store.SaveVariantUnitWithDefaultsCallCount > 0);
    }

    [Fact]
    public async Task CrossTableBarcodeConflictAndAdditionalVariantErrorFieldsAreReported()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var unit = UnitOfMeasure.Create("Box", "bx");
        store.Units.Add(unit);

        var baseProduct = await useCases.CreateProductAsync(new CreateProductInput(
            "Base", category.Id, null, null, [new CreateVariantInput("SKU-B1", 50m, BaseUnitId: store.DefaultBaseUnitId)]));
        var baseVariant = store.Products.Single().Variants.Single();
        store.VariantUnits.Add(ProductVariantUnit.Create(baseVariant.Id, unit.Id, 12m, 500m, barcode: "UNIT-BAR-99"));

        var createConflict = await useCases.CreateProductAsync(new CreateProductInput(
            "Second", category.Id, null, null,
            [
                new CreateVariantInput("SKU-B2", 60m, BaseUnitId: store.DefaultBaseUnitId),
                new CreateVariantInput("SKU-B3", 70m, Barcode: "  UNIT-BAR-99  ", BaseUnitId: store.DefaultBaseUnitId)
            ]));

        Assert.Equal(CatalogOutcome.Conflict, createConflict.Outcome);
        Assert.Contains(createConflict.Errors!, e => e.Code == "BarcodeConflict" && e.Field == "AdditionalVariants[0].Barcode");

        var addConflict = await useCases.AddVariantAsync(baseProduct.Value, new CreateVariantInput("SKU-B4", 60m, Barcode: "UNIT-BAR-99", BaseUnitId: store.DefaultBaseUnitId));
        Assert.Equal(CatalogOutcome.Conflict, addConflict.Outcome);

        var updateConflict = await useCases.UpdateVariantAsync(new UpdateVariantInput(
            baseProduct.Value, baseVariant.Id, "SKU-B1", 50m, "UNIT-BAR-99", null, null));
        Assert.Equal(CatalogOutcome.Conflict, updateConflict.Outcome);
    }

    [Fact]
    public async Task CreateProductAndAddVariantRequireBaseUnitId()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");

        var createMissing = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", category.Id, null, null, [new CreateVariantInput("SKU-NOBU", 100m)]));
        Assert.Equal(CatalogOutcome.ValidationFailed, createMissing.Outcome);
        Assert.Contains(createMissing.Errors!, e => e.Code == "Required" && e.Field == "BaseUnitId");
        Assert.Empty(store.Products);

        var created = await useCases.CreateProductAsync(new CreateProductInput(
            "Shirt", category.Id, null, null, [new CreateVariantInput("SKU-OK", 100m, BaseUnitId: store.DefaultBaseUnitId)]));
        Assert.Equal(CatalogOutcome.Succeeded, created.Outcome);

        var addMissing = await useCases.AddVariantAsync(created.Value, new CreateVariantInput("SKU-NOBU2", 120m));
        Assert.Equal(CatalogOutcome.ValidationFailed, addMissing.Outcome);
        Assert.Contains(addMissing.Errors!, e => e.Code == "Required" && e.Field == "BaseUnitId");
    }

    [Fact]
    public async Task UnitDeactivationAndFractionDisableGuardsBlockUnsafeChanges()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var unit = UnitOfMeasure.Create("Meter", "m", allowFractions: true);
        store.Units.Add(unit);

        store.UsedUnitIds.Add(unit.Id);
        var deactivateResult = await useCases.DeactivateUnitOfMeasureAsync(unit.Id);
        Assert.Equal(CatalogOutcome.Conflict, deactivateResult.Outcome);
        Assert.Equal("UnitCannotDeactivateInUse", Assert.Single(deactivateResult.Errors!).Code);
        Assert.True(unit.IsActive);

        store.FractionalUnitIds.Add(unit.Id);
        var disableFractionsResult = await useCases.UpdateUnitOfMeasureAsync(new UpdateUnitOfMeasureInput(
            unit.Id, "Meter", "m", AllowFractions: false));
        Assert.Equal(CatalogOutcome.Conflict, disableFractionsResult.Outcome);
        Assert.Equal("UnitFractionsInUse", Assert.Single(disableFractionsResult.Errors!).Code);
        Assert.True(unit.AllowFractions);

        var keepFractionsResult = await useCases.UpdateUnitOfMeasureAsync(new UpdateUnitOfMeasureInput(
            unit.Id, "Meter Updated", "m", AllowFractions: true));
        Assert.Equal(CatalogOutcome.Succeeded, keepFractionsResult.Outcome);
        Assert.Equal("Meter Updated", unit.Name);
    }

    [Fact]
    public async Task AddVariantUnitUsesAtomicStoreCallForDefaults()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var category = await CreateCategoryAsync(useCases, store, "Clothing");
        var pack = UnitOfMeasure.Create("Pack", "pk");
        store.Units.Add(pack);

        await useCases.CreateProductAsync(new CreateProductInput(
            "Socks", category.Id, null, null,
            [new CreateVariantInput("SKU-SOCK", 50m, BaseUnitId: store.DefaultBaseUnitId)]));
        var variant = store.Products.Single().Variants.Single();
        var baseUnit = store.VariantUnits.Single();

        var addPack = await useCases.AddVariantUnitAsync(new CreateProductVariantUnitInput(
            variant.Id, pack.Id, 6m, 280m, "PACK-BAR-1", IsBaseUnit: false, IsDefaultSalesUnit: true, IsDefaultPurchaseUnit: true));
        Assert.Equal(CatalogOutcome.Succeeded, addPack.Outcome);
        Assert.Equal(1, store.SaveVariantUnitWithDefaultsCallCount);
        Assert.False(baseUnit.IsDefaultSalesUnit);
        Assert.False(baseUnit.IsDefaultPurchaseUnit);
    }

    [Fact]
    public async Task CreateAndUpdateProductRejectDuplicateNameCategoryBrandCombinationOnly()
    {
        var store = new FakeCatalogStore();
        var useCases = new CatalogUseCases(store);
        var men = await CreateCategoryAsync(useCases, store, "Men");
        var women = await CreateCategoryAsync(useCases, store, "Women");
        var zaraId = (await useCases.CreateBrandAsync("Zara")).Value;
        var nikeId = (await useCases.CreateBrandAsync("Nike")).Value;

        var firstId = (await useCases.CreateProductAsync(new CreateProductInput(
            "Classic Tee", men.Id, null, zaraId,
            [new CreateVariantInput("SKU-CT1", 100m, BaseUnitId: store.DefaultBaseUnitId)]))).Value;

        // Same Name + SAME Category + SAME Brand -> rejected
        var exactDuplicate = await useCases.CreateProductAsync(new CreateProductInput(
            "  classic tee  ", men.Id, null, zaraId,
            [new CreateVariantInput("SKU-CT2", 120m, BaseUnitId: store.DefaultBaseUnitId)]));
        Assert.Equal(CatalogOutcome.Conflict, exactDuplicate.Outcome);
        Assert.Contains(exactDuplicate.Errors!, e => e.Code == "ProductNameConflict" && e.Field == "Name");

        // Same Name + DIFFERENT Category -> allowed
        var differentCategory = await useCases.CreateProductAsync(new CreateProductInput(
            "Classic Tee", women.Id, null, zaraId,
            [new CreateVariantInput("SKU-CT3", 110m, BaseUnitId: store.DefaultBaseUnitId)]));
        Assert.Equal(CatalogOutcome.Succeeded, differentCategory.Outcome);

        // Same Name + DIFFERENT Brand -> allowed
        var differentBrand = await useCases.CreateProductAsync(new CreateProductInput(
            "Classic Tee", men.Id, null, nikeId,
            [new CreateVariantInput("SKU-CT4", 130m, BaseUnitId: store.DefaultBaseUnitId)]));
        Assert.Equal(CatalogOutcome.Succeeded, differentBrand.Outcome);

        // Updating product with its own identity (different casing/whitespace) succeeds
        var selfUpdate = await useCases.UpdateProductAsync(new UpdateProductInput(
            firstId, "  CLASSIC TEE  ", men.Id, "Updated", zaraId));
        Assert.Equal(CatalogOutcome.Succeeded, selfUpdate.Outcome);

        // Updating second product to collide with first product's (Name, Category, Brand) fails
        var collidingUpdate = await useCases.UpdateProductAsync(new UpdateProductInput(
            differentCategory.Value, "classic tee", men.Id, null, zaraId));
        Assert.Equal(CatalogOutcome.Conflict, collidingUpdate.Outcome);
        Assert.Contains(collidingUpdate.Errors!, e => e.Code == "ProductNameConflict" && e.Field == "Name");
    }

    private static async Task<Category> CreateCategoryAsync(CatalogUseCases useCases, FakeCatalogStore store, string name)
    {
        var result = await useCases.CreateCategoryAsync(name);
        Assert.Equal(CatalogOutcome.Succeeded, result.Outcome);
        return store.Categories.Single(category => category.Id == result.Value);
    }

    private sealed class FakeCatalogStore : ICatalogStore
    {
        public FakeCatalogStore()
        {
            var defaultUnit = UnitOfMeasure.Create("Piece", "pc");
            Units.Add(defaultUnit);
            DefaultBaseUnitId = defaultUnit.Id;
        }

        public Guid DefaultBaseUnitId { get; }
        public List<Category> Categories { get; } = [];
        public List<Brand> Brands { get; } = [];
        public List<Product> Products { get; } = [];
        public List<UnitOfMeasure> Units { get; } = [];
        public List<ProductVariantUnit> VariantUnits { get; } = [];
        public HashSet<Guid> UsedUnitIds { get; } = [];
        public HashSet<Guid> FractionalUnitIds { get; } = [];
        public int SaveVariantUnitWithDefaultsCallCount { get; private set; }
        public HashSet<string> ExistingSkus { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExistingBarcodes { get; } = new(StringComparer.Ordinal);
        public bool NextCreateFailure { get; set; }
        public CatalogResult? NextCreateResult { get; set; }
        public CatalogResult? NextSaveProductResult { get; set; }
        public CatalogResult? NextSaveCategoryResult { get; set; }
        public CatalogResult? NextSaveBrandResult { get; set; }
        public bool NextSearchFailure { get; set; }
        public bool CancelNextSearch { get; set; }
        public CatalogSearchCriteria? LastSearchCriteria { get; private set; }

        public Task<bool> SkuExistsAsync(string sku, Guid? excludingVariantId, CancellationToken cancellationToken)
        {
            var trimmed = sku.Trim();
            if (ExistingSkus.Contains(trimmed))
            {
                return Task.FromResult(true);
            }

            return Task.FromResult(Products
                .SelectMany(product => product.Variants)
                .Any(variant => variant.Id != excludingVariantId
                    && variant.Sku.Trim().Equals(trimmed, StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingVariantId, CancellationToken cancellationToken)
        {
            if (ExistingBarcodes.Contains(barcode))
            {
                return Task.FromResult(true);
            }

            return Task.FromResult(Products
                .SelectMany(product => product.Variants)
                .Any(variant => variant.Id != excludingVariantId
                    && variant.Barcode is not null
                    && string.Equals(variant.Barcode, barcode, StringComparison.Ordinal)));
        }

        public Task<bool> CategoryNameExistsAsync(string name, Guid? parentCategoryId, Guid? excludingCategoryId, CancellationToken cancellationToken)
        {
            var key = name.Trim();
            return Task.FromResult(Categories.Any(category => !category.IsDeleted
                && category.Parent?.Id == parentCategoryId
                && category.Id != excludingCategoryId
                && category.Name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> BrandNameExistsAsync(string name, Guid? excludingBrandId, CancellationToken cancellationToken)
        {
            var key = name.Trim();
            return Task.FromResult(Brands.Any(brand => !brand.IsDeleted
                && brand.Id != excludingBrandId
                && brand.Name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.Any(product => product.CategoryId == categoryId));

        public Task<bool> CategoryHasSubcategoriesAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Categories.Any(category => !category.IsDeleted && category.Parent?.Id == categoryId));

        public Task<bool> BrandHasProductsAsync(Guid brandId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.Any(product => product.BrandId == brandId));

        public Task<bool> ProductNameExistsAsync(string name, Guid categoryId, Guid? brandId, Guid? excludingProductId, CancellationToken cancellationToken)
        {
            var key = name.Trim();
            return Task.FromResult(Products.Any(product =>
                product.Id != excludingProductId
                && product.CategoryId == categoryId
                && product.BrandId == brandId
                && product.Name.Trim().Equals(key, StringComparison.OrdinalIgnoreCase)));
        }

        public Task<Category?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken) =>
            Task.FromResult(Categories.SingleOrDefault(category => category.Id == categoryId && !category.IsDeleted));

        public Task<Brand?> GetBrandAsync(Guid brandId, CancellationToken cancellationToken) =>
            Task.FromResult(Brands.SingleOrDefault(brand => brand.Id == brandId && !brand.IsDeleted));

        public Task<Product?> GetProductAsync(Guid productId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.SingleOrDefault(product => product.Id == productId));

        public Task<ProductVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken) =>
            Task.FromResult(Products.SelectMany(product => product.Variants)
                .SingleOrDefault(variant => variant.Id == variantId));

        public Task<CatalogResult<CatalogProductResult>> GetProductDetailsAsync(Guid productId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var product = Products.SingleOrDefault(candidate => candidate.Id == productId);
            if (product is null)
            {
                return Task.FromResult(CatalogResult<CatalogProductResult>.NotFound("ProductNotFound"));
            }

            return Task.FromResult(CatalogResult<CatalogProductResult>.Success(MapProduct(product)));
        }

        public Task<CatalogResult<CatalogVariantDetailResult>> GetVariantDetailsAsync(Guid productId, Guid variantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var product = Products.SingleOrDefault(candidate => candidate.Id == productId);
            if (product is null)
            {
                return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("ProductNotFound"));
            }

            var variant = product.Variants.SingleOrDefault(candidate => candidate.Id == variantId);
            if (variant is null)
            {
                return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.NotFound("VariantNotFound"));
            }

            return Task.FromResult(CatalogResult<CatalogVariantDetailResult>.Success(new CatalogVariantDetailResult(
                variant.Id,
                product.Id,
                product.Name,
                product.IsActive,
                variant.Sku,
                variant.SellingPrice,
                variant.Barcode,
                variant.Size,
                variant.Color,
                variant.IsActive)));
        }

        public Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<CatalogCategoryResult> results = Categories
                .Where(category => !category.IsDeleted)
                .Select(category => new CatalogCategoryResult(
                    category.Id,
                    category.Name,
                    category.Parent?.Id,
                    category.Parent?.Name))
                .ToList();
            return Task.FromResult(CatalogResult<IReadOnlyList<CatalogCategoryResult>>.Success(results));
        }

        public Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<CatalogBrandResult> results = Brands
                .Where(brand => !brand.IsDeleted)
                .Select(brand => new CatalogBrandResult(brand.Id, brand.Name))
                .ToList();
            return Task.FromResult(CatalogResult<IReadOnlyList<CatalogBrandResult>>.Success(results));
        }

        public Task<CatalogResult> CreateProductAsync(Product product, CancellationToken cancellationToken) =>
            CreateProductAsync(product, [], cancellationToken);

        public Task<CatalogResult> CreateProductAsync(Product product, IReadOnlyList<ProductVariantUnit> baseUnits, CancellationToken cancellationToken)
        {
            if (NextCreateResult is not null)
            {
                var result = NextCreateResult;
                NextCreateResult = null;
                return Task.FromResult(result);
            }

            if (NextCreateFailure)
            {
                NextCreateFailure = false;
                return Task.FromResult(CatalogResult.Failure("CatalogPersistenceFailure"));
            }

            Products.Add(product);
            VariantUnits.AddRange(baseUnits);
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveProductAsync(Product product, CancellationToken cancellationToken)
        {
            if (NextSaveProductResult is not null)
            {
                var result = NextSaveProductResult;
                NextSaveProductResult = null;
                return Task.FromResult(result);
            }

            if (!Products.Contains(product))
            {
                Products.Add(product);
            }

            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> AddVariantWithBaseUnitAsync(Product product, ProductVariantUnit baseUnit, CancellationToken cancellationToken)
        {
            if (NextSaveProductResult is not null)
            {
                var result = NextSaveProductResult;
                NextSaveProductResult = null;
                return Task.FromResult(result);
            }

            if (!Products.Contains(product))
            {
                Products.Add(product);
            }

            VariantUnits.Add(baseUnit);
            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveCategoryAsync(Category category, CancellationToken cancellationToken)
        {
            if (NextSaveCategoryResult is not null)
            {
                var result = NextSaveCategoryResult;
                NextSaveCategoryResult = null;
                return Task.FromResult(result);
            }

            if (!Categories.Contains(category))
            {
                Categories.Add(category);
            }

            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveBrandAsync(Brand brand, CancellationToken cancellationToken)
        {
            if (NextSaveBrandResult is not null)
            {
                var result = NextSaveBrandResult;
                NextSaveBrandResult = null;
                return Task.FromResult(result);
            }

            if (!Brands.Contains(brand))
            {
                Brands.Add(brand);
            }

            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken)
        {
            if (CancelNextSearch)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (NextSearchFailure)
            {
                NextSearchFailure = false;
                return Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Failure("CatalogSearchFailure"));
            }

            LastSearchCriteria = criteria;

            IEnumerable<Product> query = Products;
            if (!criteria.IncludeInactive)
            {
                query = query.Where(product => product.IsActive);
            }

            if (!string.IsNullOrWhiteSpace(criteria.Name))
            {
                query = query.Where(product => product.Name.Contains(criteria.Name, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(criteria.Description))
            {
                query = query.Where(product => product.Description is not null
                    && product.Description.Contains(criteria.Description, StringComparison.OrdinalIgnoreCase));
            }

            if (criteria.CategoryId.HasValue)
            {
                query = query.Where(product => product.CategoryId == criteria.CategoryId.Value);
            }

            if (criteria.BrandId.HasValue)
            {
                query = query.Where(product => product.BrandId == criteria.BrandId.Value);
            }

            var results = new List<CatalogProductResult>();
            foreach (var product in query)
            {
                var variants = product.Variants.AsEnumerable();
                if (!criteria.IncludeInactive)
                {
                    variants = variants.Where(variant => variant.IsActive);
                }

                if (!string.IsNullOrWhiteSpace(criteria.Size))
                {
                    variants = variants.Where(variant => variant.Size is not null
                        && variant.Size.Contains(criteria.Size, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(criteria.Color))
                {
                    variants = variants.Where(variant => variant.Color is not null
                        && variant.Color.Contains(criteria.Color, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(criteria.Sku))
                {
                    variants = variants.Where(variant => variant.Sku.Equals(criteria.Sku, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(criteria.Barcode))
                {
                    variants = variants.Where(variant => variant.Barcode is not null
                        && string.Equals(variant.Barcode, criteria.Barcode, StringComparison.Ordinal));
                }

                var matchedVariants = variants.Select(MapVariant).ToList();
                if (matchedVariants.Count > 0 || (criteria.IncludeInactive && product.Variants.All(v => !v.IsActive)))
                {
                    results.Add(new CatalogProductResult(
                        product.Id,
                        product.Name,
                        product.Description,
                        product.CategoryId,
                        product.Category.Name,
                        product.BrandId,
                        product.Brand?.Name,
                        product.IsActive,
                        matchedVariants));
                }
            }

            return Task.FromResult(CatalogResult<IReadOnlyList<CatalogProductResult>>.Success(results));
        }

        private static CatalogProductResult MapProduct(Product product) =>
            new(
                product.Id,
                product.Name,
                product.Description,
                product.CategoryId,
                product.Category.Name,
                product.BrandId,
                product.Brand?.Name,
                product.IsActive,
                product.Variants.Select(MapVariant).ToList());

        private static CatalogVariantResult MapVariant(ProductVariant variant) =>
            new(
                variant.Id,
                variant.Sku,
                variant.SellingPrice,
                variant.Barcode,
                variant.Size,
                variant.Color,
                variant.IsActive);

        public Task<bool> VariantUnitBarcodeExistsAsync(string barcode, Guid? excludingVariantUnitId, CancellationToken cancellationToken) =>
            Task.FromResult(VariantUnits.Any(u => u.Id != excludingVariantUnitId
                && u.Barcode is not null
                && string.Equals(u.Barcode, barcode, StringComparison.Ordinal)));
        public Task<bool> UnitOfMeasureNameExistsAsync(string name, Guid? excludingUnitId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> ProductVariantUnitExistsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) =>
            Task.FromResult(VariantUnits.Any(u => u.ProductVariantId == productVariantId && u.UnitOfMeasureId == unitOfMeasureId));
        public Task<bool> IsVariantUnitUsedInTransactionsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsUnitOfMeasureUsedAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) =>
            Task.FromResult(UsedUnitIds.Contains(unitOfMeasureId));
        public Task<bool> IsUnitOfMeasureUsedWithFractionsAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) =>
            Task.FromResult(FractionalUnitIds.Contains(unitOfMeasureId));
        public Task<CatalogResult> DeleteUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
        public Task<UnitOfMeasure?> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) =>
            Task.FromResult(Units.SingleOrDefault(u => u.Id == unitOfMeasureId));
        public Task<ProductVariantUnit?> GetVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken) =>
            Task.FromResult(VariantUnits.SingleOrDefault(u => u.Id == variantUnitId));
        public Task<ProductVariantUnit?> GetVariantUnitByVariantAndUnitAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken) =>
            Task.FromResult(VariantUnits.SingleOrDefault(u => u.ProductVariantId == productVariantId && u.UnitOfMeasureId == unitOfMeasureId));
        public Task<IReadOnlyList<ProductVariantUnit>> GetVariantUnitsForUpdateAsync(Guid productVariantId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProductVariantUnit>>(VariantUnits.Where(u => u.ProductVariantId == productVariantId).ToList());
        public Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive, CancellationToken cancellationToken) => Task.FromResult(CatalogResult<IReadOnlyList<UnitOfMeasureResult>>.Success([]));
        public Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive, CancellationToken cancellationToken) => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));
        public Task<CatalogResult> SaveUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());
        public Task<CatalogResult> SaveVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken)
        {
            if (!VariantUnits.Contains(variantUnit))
            {
                VariantUnits.Add(variantUnit);
            }

            return Task.FromResult(CatalogResult.Success());
        }

        public Task<CatalogResult> SaveVariantUnitWithDefaultsAsync(
            ProductVariantUnit variantUnit,
            IReadOnlyList<ProductVariantUnit> unitsToUpdate,
            ProductVariant? baseVariantToSync,
            CancellationToken cancellationToken)
        {
            SaveVariantUnitWithDefaultsCallCount++;
            if (!VariantUnits.Contains(variantUnit))
            {
                VariantUnits.Add(variantUnit);
            }

            return Task.FromResult(CatalogResult.Success());
        }
        public Task<CatalogResult> DeleteVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken) => Task.FromResult(CatalogResult.Success());

        public async Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(CatalogSearchCriteria criteria, int pageNumber, int pageSize, CancellationToken cancellationToken)
        {
            var unpaged = await SearchAsync(criteria, cancellationToken);
            if (unpaged.Outcome != CatalogOutcome.Succeeded || unpaged.Value is null)
            {
                return new CatalogResult<CatalogPagedSearchResult>(unpaged.Outcome, default, unpaged.Errors);
            }

            var all = unpaged.Value;
            var items = all.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            return CatalogResult<CatalogPagedSearchResult>.Success(new CatalogPagedSearchResult(
                items,
                all.Count,
                pageNumber,
                pageSize,
                all.Count(p => p.IsActive),
                all.Count(p => !p.IsActive),
                all.Sum(p => p.Variants.Count)));
        }
    }
}
