using ClothingStoreERP.Domain.Catalog;

namespace ClothingStoreERP.UnitTests.Catalog;

public sealed class ProductCatalogDomainTests
{
    [Fact]
    public void CategoryAndBrandNamesAreValidAndTrimmed()
    {
        var category = Category.Create("  Ladies Wear  ");
        var brand = Brand.Create("  Example  Brand  ");

        Assert.Equal("Ladies Wear", category.Name);
        Assert.Equal("Example  Brand", brand.Name);
        Assert.Equal("LADIES WEAR", category.GetNameComparisonKey());
        Assert.Equal("EXAMPLE  BRAND", brand.GetNameComparisonKey());
    }

    [Fact]
    public void CategoryAndBrandRejectNullEmptyAndWhitespaceNames()
    {
        Assert.Throws<ArgumentNullException>(() => Category.Create(null!));
        Assert.Throws<ArgumentException>(() => Category.Create(""));
        Assert.Throws<ArgumentException>(() => Category.Create("   "));

        Assert.Throws<ArgumentNullException>(() => Brand.Create(null!));
        Assert.Throws<ArgumentException>(() => Brand.Create(""));
        Assert.Throws<ArgumentException>(() => Brand.Create("   "));
    }

    [Fact]
    public void CategoryAndBrandPreserveInternalWhitespace()
    {
        var category = Category.Create("Ladies   Wear");
        var brand = Brand.Create("Example  Brand");

        Assert.Equal("Ladies   Wear", category.Name);
        Assert.Equal("Example  Brand", brand.Name);
    }

    [Fact]
    public void BrandUpdateNameTrimsPreservesInternalWhitespaceAndRejectsInvalidValues()
    {
        var brand = Brand.Create("Original Brand");
        var originalId = brand.Id;

        brand.UpdateName("  Updated   Brand  ");
        Assert.Equal(originalId, brand.Id);
        Assert.Equal("Updated   Brand", brand.Name);
        Assert.Equal("UPDATED   BRAND", brand.GetNameComparisonKey());

        Assert.Throws<ArgumentNullException>(() => brand.UpdateName(null!));
        Assert.Throws<ArgumentException>(() => brand.UpdateName(""));
        Assert.Throws<ArgumentException>(() => brand.UpdateName("   "));
        Assert.Equal("Updated   Brand", brand.Name);
    }

    [Fact]
    public void CategoryAndBrandMayShareTheSameName()
    {
        var category = Category.Create("Shared Name");
        var brand = Brand.Create("shared name");

        Assert.Equal("Shared Name", category.Name);
        Assert.Equal("shared name", brand.Name);
        Assert.Equal("SHARED NAME", category.GetNameComparisonKey());
        Assert.Equal("SHARED NAME", brand.GetNameComparisonKey());
    }

    [Fact]
    public void CategoryCreationEstablishesParentAndChildRelationships()
    {
        var parent = Category.Create("Clothing");
        var child = Category.Create("Shirts", parent);

        Assert.Same(parent, child.Parent);
        Assert.Contains(child, parent.Children);
        Assert.Empty(child.Children);
    }

    [Fact]
    public void ProductCreationRequiresAndIncludesAnInitialVariantAndOneCategory()
    {
        var category = Category.Create("Clothing");
        var variant = ProductVariant.Create("SKU-001", 100m);

        var product = Product.Create("T-Shirt", category, [variant]);

        Assert.Same(category, product.Category);
        Assert.Equal(category.Id, product.CategoryId);
        Assert.Contains(product, category.Products);
        Assert.Single(product.Variants);
        Assert.Same(variant, product.Variants.Single());
        Assert.Same(product, variant.Product);

        Assert.Throws<ArgumentException>(() => Product.Create("T-Shirt", category, []));
        Assert.Throws<ArgumentNullException>(() => Product.Create("T-Shirt", null!, [variant]));
    }

    [Fact]
    public void VariantCannotBeAddedToASecondProduct()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);
        var firstProduct = Product.Create("First", Category.Create("Clothing"), [variant]);
        var secondProduct = Product.Create("Second", Category.Create("Accessories"),
            [ProductVariant.Create("SKU-002", 120m)]);

        Assert.Throws<InvalidOperationException>(() => secondProduct.AddVariant(variant));
        Assert.Same(firstProduct, variant.Product);
        Assert.DoesNotContain(variant, secondProduct.Variants);
    }

    [Fact]
    public void ProductCreationDoesNotPartiallyAttachInitialVariantsWhenOneIsAlreadyOwned()
    {
        var unownedVariant = ProductVariant.Create("SKU-001", 100m);
        var ownedVariant = ProductVariant.Create("SKU-002", 120m);
        var originalProduct = Product.Create("Original", Category.Create("Clothing"), [ownedVariant]);

        Assert.Throws<InvalidOperationException>(() => Product.Create(
            "Second",
            Category.Create("Accessories"),
            [unownedVariant, ownedVariant]));

        Assert.Null(unownedVariant.Product);
        Assert.Same(originalProduct, ownedVariant.Product);
    }

    [Fact]
    public void ProductCreationSupportsMultipleDistinctInitialVariants()
    {
        var firstVariant = ProductVariant.Create("SKU-001", 100m);
        var secondVariant = ProductVariant.Create("SKU-002", 120m);

        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [firstVariant, secondVariant]);

        Assert.Equal(2, product.Variants.Count);
        Assert.All(product.Variants, variant => Assert.Same(product, variant.Product));
    }

    [Fact]
    public void ProductRequiresName()
    {
        var category = Category.Create("Clothing");
        var variant = ProductVariant.Create("SKU-001", 100m);

        Assert.Throws<ArgumentException>(() => Product.Create(" ", category, [variant]));
    }

    [Fact]
    public void ProductAllowsOptionalDescriptionAndBrand()
    {
        var category = Category.Create("Clothing");
        var brand = Brand.Create("Example Brand");
        var product = Product.Create("T-Shirt", category, [ProductVariant.Create("SKU-001", 100m)], "Cotton", brand);

        Assert.Equal("Cotton", product.Description);
        Assert.Same(brand, product.Brand);
        Assert.Equal(brand.Id, product.BrandId);
        Assert.Contains(product, brand.Products);

        var productWithoutBrand = Product.Create("Pants", category, [ProductVariant.Create("SKU-002", 200m)]);
        Assert.Null(productWithoutBrand.Brand);
        Assert.Null(productWithoutBrand.BrandId);
    }

    [Fact]
    public void MultipleProductsCanShareOneBrand()
    {
        var category = Category.Create("Clothing");
        var brand = Brand.Create("Example Brand");
        var firstProduct = Product.Create("First", category, [ProductVariant.Create("SKU-001", 100m)], brand: brand);
        var secondProduct = Product.Create("Second", category, [ProductVariant.Create("SKU-002", 200m)], brand: brand);

        Assert.Same(brand, firstProduct.Brand);
        Assert.Same(brand, secondProduct.Brand);
        Assert.Equal(2, brand.Products.Count);
        Assert.Contains(firstProduct, brand.Products);
        Assert.Contains(secondProduct, brand.Products);
    }

    [Fact]
    public void UpdatingProductAssociationsKeepsCategoryAndBrandMembershipsConsistent()
    {
        var originalCategory = Category.Create("Clothing");
        var newCategory = Category.Create("Accessories");
        var originalBrand = Brand.Create("Old Brand");
        var newBrand = Brand.Create("New Brand");
        var product = Product.Create("T-Shirt", originalCategory, [ProductVariant.Create("SKU-001", 100m)], brand: originalBrand);

        product.UpdateDetails("T-Shirt Updated", newCategory, brand: newBrand);

        Assert.DoesNotContain(product, originalCategory.Products);
        Assert.Contains(product, newCategory.Products);
        Assert.DoesNotContain(product, originalBrand.Products);
        Assert.Contains(product, newBrand.Products);
        Assert.Same(newCategory, product.Category);
        Assert.Same(newBrand, product.Brand);
    }

    [Fact]
    public void ProductBrandCanBeRemovedWithoutChangingItsCategory()
    {
        var category = Category.Create("Clothing");
        var brand = Brand.Create("Example Brand");
        var product = Product.Create("T-Shirt", category, [ProductVariant.Create("SKU-001", 100m)], brand: brand);

        product.UpdateDetails("T-Shirt", category, brand: null);

        Assert.Null(product.Brand);
        Assert.DoesNotContain(product, brand.Products);
        Assert.Same(category, product.Category);
        Assert.Contains(product, category.Products);
    }

    [Fact]
    public void DuplicateProductNamesAreAllowed()
    {
        var category = Category.Create("Clothing");
        var first = Product.Create("Basic T-Shirt", category, [ProductVariant.Create("SKU-001", 100m)]);
        var second = Product.Create("Basic T-Shirt", category, [ProductVariant.Create("SKU-002", 120m)]);

        Assert.Equal(first.Name, second.Name);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void VariantRequiresSkuAndSupportsZeroAndTwoDecimalPlaces()
    {
        Assert.Throws<ArgumentException>(() => ProductVariant.Create(" ", 100m));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProductVariant.Create("SKU-001", -0.01m));
        Assert.Throws<ArgumentException>(() => ProductVariant.Create("SKU-001", 10.001m));

        var zeroPriceVariant = ProductVariant.Create("SKU-001", 0m);
        var twoDecimalPriceVariant = ProductVariant.Create("SKU-002", 10.25m);

        Assert.Equal(0m, zeroPriceVariant.SellingPrice);
        Assert.Equal(10.25m, twoDecimalPriceVariant.SellingPrice);
    }

    [Fact]
    public void SellingPriceChangesRejectInvalidValuesWithoutChangingCurrentPrice()
    {
        var variant = ProductVariant.Create("SKU-001", 10.25m);

        Assert.Throws<ArgumentOutOfRangeException>(() => variant.ChangeSellingPrice(-0.01m));
        Assert.Equal(10.25m, variant.SellingPrice);

        Assert.Throws<ArgumentException>(() => variant.ChangeSellingPrice(10.001m));
        Assert.Equal(10.25m, variant.SellingPrice);

        variant.ChangeSellingPrice(20.50m);
        Assert.Equal(20.50m, variant.SellingPrice);
    }

    [Fact]
    public void DomainDoesNotEnforceCatalogWideCategoryOrBrandNameUniqueness()
    {
        var categoryOne = Category.Create("Clothing");
        var categoryTwo = Category.Create("  clothing  ");
        var brandOne = Brand.Create("Example Brand");
        var brandTwo = Brand.Create("  EXAMPLE BRAND  ");

        Assert.Equal("Clothing", categoryOne.Name);
        Assert.Equal("clothing", categoryTwo.Name);
        Assert.Equal("Example Brand", brandOne.Name);
        Assert.Equal("EXAMPLE BRAND", brandTwo.Name);
    }

    [Fact]
    public void IdenticalSizeAndColorCombinationsAreAllowedWithDistinctSkus()
    {
        var product = Product.Create("T-Shirt", Category.Create("Clothing"),
        [
            ProductVariant.Create("SKU-001", 100m, size: "M", color: "Blue"),
            ProductVariant.Create("SKU-002", 110m, size: "M", color: "Blue")
        ]);

        Assert.Equal(2, product.Variants.Count);
        Assert.All(product.Variants, variant =>
        {
            Assert.Equal("M", variant.Size);
            Assert.Equal("Blue", variant.Color);
        });
    }

    [Fact]
    public void SizeOnlyAndColorOnlyVariantsAreAllowed()
    {
        var sizeOnly = ProductVariant.Create("SKU-001", 100m, size: "M");
        var colorOnly = ProductVariant.Create("SKU-002", 110m, color: "Blue");

        Assert.Equal("M", sizeOnly.Size);
        Assert.Null(sizeOnly.Color);
        Assert.Null(colorOnly.Size);
        Assert.Equal("Blue", colorOnly.Color);
    }

    [Fact]
    public void SkuComparisonIsTrimmedAndCaseInsensitiveWithinOneProduct()
    {
        var product = Product.Create("T-Shirt", Category.Create("Clothing"),
            [ProductVariant.Create("  ABC-123  ", 100m)]);

        var createdVariant = product.Variants.Single();
        Assert.Equal("ABC-123", createdVariant.Sku);

        Assert.Throws<InvalidOperationException>(() =>
            product.AddVariant(ProductVariant.Create("abc-123", 120m)));
    }

    [Fact]
    public void CatalogWideSkuUniquenessIsNotEnforcedAcrossProducts()
    {
        var category = Category.Create("Clothing");
        var first = Product.Create("First", category, [ProductVariant.Create("ABC-123", 100m)]);
        var second = Product.Create("Second", category, [ProductVariant.Create("ABC-123", 200m)]);

        Assert.Equal("ABC-123", first.Variants.Single().Sku);
        Assert.Equal("ABC-123", second.Variants.Single().Sku);
    }

    [Fact]
    public void DuplicateInitialVariantSkusAreRejectedWithinProduct()
    {
        var variants = new[]
        {
            ProductVariant.Create("  ABC-123  ", 100m),
            ProductVariant.Create("abc-123", 120m)
        };

        Assert.Throws<InvalidOperationException>(() => Product.Create("T-Shirt", Category.Create("Clothing"), variants));
    }

    [Fact]
    public void DeactivatedAndRetainedSkusCannotBeReusedWithinOneProduct()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);
        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [variant]);

        variant.Deactivate();

        Assert.False(variant.IsActive);
        Assert.Throws<InvalidOperationException>(() =>
            product.AddVariant(ProductVariant.Create(" sku-001 ", 120m)));
    }

    [Fact]
    public void DuplicateSkuChangesAreRejectedAndOriginalSkuIsRetained()
    {
        var firstVariant = ProductVariant.Create("SKU-001", 100m);
        var secondVariant = ProductVariant.Create("SKU-002", 120m);
        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [firstVariant, secondVariant]);

        Assert.Throws<InvalidOperationException>(() => product.ChangeVariantSku(firstVariant.Id, " sku-002 "));
        Assert.Equal("SKU-001", firstVariant.Sku);

        product.ChangeVariantSku(firstVariant.Id, "SKU-003");
        Assert.Equal("SKU-003", firstVariant.Sku);
        Assert.Throws<InvalidOperationException>(() => product.ChangeVariantSku(firstVariant.Id, "SKU-001"));
        Assert.Equal("SKU-003", firstVariant.Sku);
    }

    [Fact]
    public void VariantFixedFieldsAndSkuCanBeMaintainedWithinTheProduct()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);
        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [variant]);

        variant.UpdateFixedFields("L", "Green");
        product.ChangeVariantSku(variant.Id, "SKU-002");

        Assert.Equal("L", variant.Size);
        Assert.Equal("Green", variant.Color);
        Assert.Equal("SKU-002", variant.Sku);
    }

    [Fact]
    public void OptionalBarcodeCanBeAddedReplacedAndRemoved()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);

        Assert.Null(variant.Barcode);

        variant.ReplaceBarcode("BARCODE-1");
        Assert.Equal("BARCODE-1", variant.Barcode);

        variant.ReplaceBarcode("BARCODE-2");
        Assert.Equal("BARCODE-2", variant.Barcode);

        variant.RemoveBarcode();
        Assert.Null(variant.Barcode);
    }

    [Fact]
    public void ProductAndVariantActivationAreIndependent()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);
        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [variant]);

        product.Deactivate();

        Assert.False(product.IsActive);
        Assert.True(variant.IsActive);

        variant.Deactivate();
        Assert.False(variant.IsActive);
        Assert.False(product.IsActive);

        product.Activate();
        Assert.True(product.IsActive);
        Assert.False(variant.IsActive);
    }

    [Fact]
    public void VariantHasNoRequiredSizeOrColorAndCanBeReactivatedWithoutHardDeletion()
    {
        var variant = ProductVariant.Create("SKU-001", 100m);

        Assert.Null(variant.Size);
        Assert.Null(variant.Color);

        variant.Deactivate();
        Assert.False(variant.IsActive);

        variant.Activate();
        Assert.True(variant.IsActive);
    }

    [Fact]
    public void ProductAndVariantSupportOptionalImagePathsAndTrimThem()
    {
        var variant = ProductVariant.Create("SKU-001", 100m, imagePath: "  /uploads/catalog/v1.webp  ");
        var product = Product.Create("T-Shirt", Category.Create("Clothing"), [variant], imagePath: "  /uploads/catalog/p1.png  ");

        Assert.Equal("/uploads/catalog/p1.png", product.ImagePath);
        Assert.Equal("/uploads/catalog/v1.webp", variant.ImagePath);

        product.SetImage("   ");
        variant.SetImage(null);

        Assert.Null(product.ImagePath);
        Assert.Null(variant.ImagePath);

        Assert.Throws<ArgumentException>(() => product.SetImage(new string('a', Product.ImagePathMaxLength + 1)));
        Assert.Throws<ArgumentException>(() => variant.SetImage(new string('a', ProductVariant.ImagePathMaxLength + 1)));
    }

    [Fact]
    public void VariantSupportsOptionalNonNegativeDefaultPurchasePriceWithTwoDecimals()
    {
        var variant = ProductVariant.Create("SKU-001", 150m, defaultPurchasePrice: 80.50m);
        Assert.Equal(80.50m, variant.DefaultPurchasePrice);

        variant.ChangeDefaultPurchasePrice(0m);
        Assert.Equal(0m, variant.DefaultPurchasePrice);

        variant.ChangeDefaultPurchasePrice(null);
        Assert.Null(variant.DefaultPurchasePrice);

        Assert.Throws<ArgumentOutOfRangeException>(() => variant.ChangeDefaultPurchasePrice(-1m));
        Assert.Throws<ArgumentException>(() => variant.ChangeDefaultPurchasePrice(10.123m));
        Assert.Null(variant.DefaultPurchasePrice);
    }

    [Fact]
    public void VariantBarcodeIsTrimmedOnCreateAndReplace()
    {
        var variant = ProductVariant.Create("SKU-001", 100m, barcode: "  2001234567893  ");
        Assert.Equal("2001234567893", variant.Barcode);

        variant.ReplaceBarcode("  BAR-TRIM  ");
        Assert.Equal("BAR-TRIM", variant.Barcode);
    }
}
