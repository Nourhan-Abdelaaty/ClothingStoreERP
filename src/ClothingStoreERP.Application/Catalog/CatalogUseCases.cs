using System.Security.Cryptography;
using ClothingStoreERP.Domain.Catalog;

namespace ClothingStoreERP.Application.Catalog;

public sealed class CatalogUseCases : ICatalogUseCases
{
    private const string GeneratedSkuAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int GeneratedSkuLength = 6;
    private const int MaxSkuGenerationAttempts = 20;

    private readonly ICatalogStore _store;

    public CatalogUseCases(ICatalogStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public async Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<CatalogError>();
            if (string.IsNullOrWhiteSpace(input.Name))
            {
                errors.Add(new CatalogError("Required", nameof(input.Name), "Product Name is required."));
            }

            if (input.InitialVariants is null || input.InitialVariants.Count == 0)
            {
                errors.Add(new CatalogError("Required", nameof(input.InitialVariants), "A Product requires at least one initial Variant."));
            }

            var category = await _store.GetCategoryAsync(input.CategoryId, cancellationToken);
            if (category is null)
            {
                errors.Add(new CatalogError("NotFound", nameof(input.CategoryId), "The selected Category was not found."));
            }

            Brand? brand = null;
            if (input.BrandId.HasValue)
            {
                brand = await _store.GetBrandAsync(input.BrandId.Value, cancellationToken);
                if (brand is null)
                {
                    errors.Add(new CatalogError("NotFound", nameof(input.BrandId), "The selected Brand was not found."));
                }
            }

            var skuKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var barcodes = new HashSet<string>(StringComparer.Ordinal);
            var variants = new List<ProductVariant>();

            if (input.InitialVariants is not null)
            {
                foreach (var variantInput in input.InitialVariants)
                {
                    ArgumentNullException.ThrowIfNull(variantInput);

                    var sku = await ResolveUniqueSkuAsync(variantInput.Sku, skuKeys, cancellationToken);
                    if (!skuKeys.Add(sku.Trim()))
                    {
                        errors.Add(new CatalogError("DuplicateSku", nameof(variantInput.Sku), "Duplicate SKUs are not allowed within the initial Variants."));
                    }

                    if (!string.IsNullOrWhiteSpace(variantInput.Sku) && await _store.SkuExistsAsync(sku, null, cancellationToken))
                    {
                        errors.Add(new CatalogError("SkuConflict", nameof(variantInput.Sku), "The SKU is already used in the catalog."));
                    }

                    if (variantInput.Barcode is not null)
                    {
                        if (string.IsNullOrWhiteSpace(variantInput.Barcode))
                        {
                            errors.Add(new CatalogError("InvalidBarcode", nameof(variantInput.Barcode), "A Barcode cannot be blank."));
                        }
                        else if (!barcodes.Add(variantInput.Barcode))
                        {
                            errors.Add(new CatalogError("DuplicateBarcode", nameof(variantInput.Barcode), "Duplicate Barcodes are not allowed within the initial Variants."));
                        }
                        else if (await _store.BarcodeExistsAsync(variantInput.Barcode, null, cancellationToken))
                        {
                            errors.Add(new CatalogError("BarcodeConflict", nameof(variantInput.Barcode), "The Barcode is already assigned to another Variant."));
                        }
                    }

                    try
                    {
                        variants.Add(ProductVariant.Create(
                            sku,
                            variantInput.SellingPrice,
                            variantInput.Barcode,
                            variantInput.Size,
                            variantInput.Color));
                    }
                    catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException)
                    {
                        errors.Add(new CatalogError("InvalidVariant", null, exception.Message));
                    }
                }
            }

            if (errors.Count > 0)
            {
                if (errors.All(error => error.Code is "SkuConflict" or "BarcodeConflict" or "DuplicateSku" or "DuplicateBarcode"))
                {
                    return new CatalogResult<Guid>(CatalogOutcome.Conflict, default, errors);
                }

                return CatalogResult<Guid>.Validation(errors.ToArray());
            }

            try
{
                var product = Product.Create(input.Name, category!, variants, input.Description, brand);
                var persistenceResult = await _store.CreateProductAsync(product, cancellationToken);
                if (persistenceResult.Outcome != CatalogOutcome.Succeeded)
                {
                    return MapNonSuccessResult<Guid>(persistenceResult);
                }

                return CatalogResult<Guid>.Success(product.Id);
            }
            catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidProduct", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.GetProductDetailsAsync(productId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogProductResult>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<CatalogError>();
            if (string.IsNullOrWhiteSpace(input.Name))
            {
                errors.Add(new CatalogError("Required", nameof(input.Name), "Product Name is required."));
            }

            var product = await _store.GetProductAsync(input.ProductId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            var category = await _store.GetCategoryAsync(input.CategoryId, cancellationToken);
            if (category is null)
            {
                errors.Add(new CatalogError("NotFound", nameof(input.CategoryId), "The selected Category was not found."));
            }

            Brand? brand = null;
            if (input.BrandId.HasValue)
            {
                brand = await _store.GetBrandAsync(input.BrandId.Value, cancellationToken);
                if (brand is null)
                {
                    errors.Add(new CatalogError("NotFound", nameof(input.BrandId), "The selected Brand was not found."));
                }
            }

            if (errors.Count > 0)
            {
                return CatalogResult.Validation(errors.ToArray());
            }

            try
            {
                product.UpdateDetails(input.Name, category!, input.Description, brand);
                return await _store.SaveProductAsync(product, cancellationToken);
            }
            catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
            {
                return CatalogResult.Validation(new CatalogError("InvalidProduct", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        try
        {
            var product = await _store.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            product.Activate();
            return await _store.SaveProductAsync(product, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        try
        {
            var product = await _store.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            product.Deactivate();
            return await _store.SaveProductAsync(product, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var product = await _store.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                return CatalogResult<Guid>.NotFound("ProductNotFound");
            }

            var sku = await ResolveUniqueSkuAsync(input.Sku, null, cancellationToken);
            if (!string.IsNullOrWhiteSpace(input.Sku) && await _store.SkuExistsAsync(sku, null, cancellationToken))
            {
                return CatalogResult<Guid>.Conflict("SkuConflict", nameof(input.Sku), "The SKU is already used in the catalog.");
            }

            if (input.Barcode is not null)
            {
                if (string.IsNullOrWhiteSpace(input.Barcode))
                {
                    return CatalogResult<Guid>.Validation(new CatalogError("InvalidBarcode", nameof(input.Barcode), "A Barcode cannot be blank."));
                }

                if (await _store.BarcodeExistsAsync(input.Barcode, null, cancellationToken))
                {
                    return CatalogResult<Guid>.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned to another Variant.");
                }
            }

            try
            {
                var variant = ProductVariant.Create(sku, input.SellingPrice, input.Barcode, input.Size, input.Color);
                product.AddVariant(variant);
                var persistenceResult = await _store.SaveProductAsync(product, cancellationToken);
                if (persistenceResult.Outcome != CatalogOutcome.Succeeded)
                {
                    return MapNonSuccessResult<Guid>(persistenceResult);
                }

                return CatalogResult<Guid>.Success(variant.Id);
            }
            catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidVariant", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.GetVariantDetailsAsync(productId, variantId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogVariantDetailResult>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var product = await _store.GetProductAsync(input.ProductId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            var variant = product.Variants.SingleOrDefault(candidate => candidate.Id == input.VariantId);
            if (variant is null)
            {
                return CatalogResult.NotFound("VariantNotFound");
            }

            if (string.IsNullOrWhiteSpace(input.Sku))
            {
                return CatalogResult.Validation(new CatalogError("Required", nameof(input.Sku), "SKU is required."));
            }

            var trimmedSku = input.Sku.Trim();
            if (await _store.SkuExistsAsync(trimmedSku, input.VariantId, cancellationToken))
            {
                return CatalogResult.Conflict("SkuConflict", nameof(input.Sku), "The SKU is already used in the catalog.");
            }

            if (input.Barcode is not null)
            {
                if (string.IsNullOrWhiteSpace(input.Barcode))
                {
                    return CatalogResult.Validation(new CatalogError("InvalidBarcode", nameof(input.Barcode), "A Barcode cannot be blank."));
                }

                if (await _store.BarcodeExistsAsync(input.Barcode, input.VariantId, cancellationToken))
                {
                    return CatalogResult.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned to another Variant.");
                }
            }

            try
            {
                product.ChangeVariantSku(input.VariantId, input.Sku);
                variant.ChangeSellingPrice(input.SellingPrice);
                variant.UpdateFixedFields(input.Size, input.Color);
                if (input.Barcode is null)
                {
                    variant.RemoveBarcode();
                }
                else
                {
                    variant.ReplaceBarcode(input.Barcode);
                }

                return await _store.SaveProductAsync(product, cancellationToken);
            }
            catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException or InvalidOperationException)
            {
                return CatalogResult.Validation(new CatalogError("InvalidVariant", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        try
        {
            var product = await _store.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            var variant = product.Variants.SingleOrDefault(candidate => candidate.Id == variantId);
            if (variant is null)
            {
                return CatalogResult.NotFound("VariantNotFound");
            }

            variant.Activate();
            return await _store.SaveProductAsync(product, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default)
    {
        try
        {
            var product = await _store.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                return CatalogResult.NotFound("ProductNotFound");
            }

            var variant = product.Variants.SingleOrDefault(candidate => candidate.Id == variantId);
            if (variant is null)
            {
                return CatalogResult.NotFound("VariantNotFound");
            }

            variant.Deactivate();
            return await _store.SaveProductAsync(product, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return CatalogResult<Guid>.Validation(new CatalogError("Required", nameof(name), "Category Name is required."));
            }

            if (await _store.CategoryNameExistsAsync(name.Trim(), null, cancellationToken))
            {
                return CatalogResult<Guid>.Conflict("CategoryNameConflict", nameof(name), "The Category Name is already used.");
            }

            Category? parent = null;
            if (parentCategoryId.HasValue)
            {
                parent = await _store.GetCategoryAsync(parentCategoryId.Value, cancellationToken);
                if (parent is null)
                {
                    return CatalogResult<Guid>.NotFound("CategoryNotFound");
                }
            }

            try
            {
                var category = Category.Create(name, parent);
                var persistenceResult = await _store.SaveCategoryAsync(category, cancellationToken);
                if (persistenceResult.Outcome != CatalogOutcome.Succeeded)
                {
                    return MapNonSuccessResult<Guid>(persistenceResult);
                }

                return CatalogResult<Guid>.Success(category.Id);
            }
            catch (ArgumentException exception)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidCategory", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return CatalogResult.Validation(new CatalogError("Required", nameof(name), "Category Name is required."));
            }

            var category = await _store.GetCategoryAsync(categoryId, cancellationToken);
            if (category is null)
            {
                return CatalogResult.NotFound("CategoryNotFound");
            }

            if (await _store.CategoryNameExistsAsync(name.Trim(), categoryId, cancellationToken))
            {
                return CatalogResult.Conflict("CategoryNameConflict", nameof(name), "The Category Name is already used.");
            }

            try
            {
                category.UpdateName(name);
                return await _store.SaveCategoryAsync(category, cancellationToken);
            }
            catch (ArgumentException exception)
            {
                return CatalogResult.Validation(new CatalogError("InvalidCategory", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        try
        {
            var category = await _store.GetCategoryAsync(categoryId, cancellationToken);
            if (category is null || category.IsDeleted)
            {
                return CatalogResult.NotFound("CategoryNotFound");
            }

            if (await _store.CategoryHasProductsAsync(categoryId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "CategoryInUse",
                    nameof(categoryId),
                    "This Category cannot be deleted because it is referenced by one or more products.");
            }

            if (await _store.CategoryHasSubcategoriesAsync(categoryId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "CategoryHasSubcategories",
                    nameof(categoryId),
                    "This Category cannot be deleted because it has existing subcategories.");
            }

            category.SoftDelete(DateTimeOffset.UtcNow);
            return await _store.SaveCategoryAsync(category, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.ListCategoriesAsync(cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogCategoryResult>>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return CatalogResult<Guid>.Validation(new CatalogError("Required", nameof(name), "Brand Name is required."));
            }

            if (await _store.BrandNameExistsAsync(name.Trim(), null, cancellationToken))
            {
                return CatalogResult<Guid>.Conflict("BrandNameConflict", nameof(name), "The Brand Name is already used.");
            }

            try
            {
                var brand = Brand.Create(name);
                var persistenceResult = await _store.SaveBrandAsync(brand, cancellationToken);
                if (persistenceResult.Outcome != CatalogOutcome.Succeeded)
                {
                    return MapNonSuccessResult<Guid>(persistenceResult);
                }

                return CatalogResult<Guid>.Success(brand.Id);
            }
            catch (ArgumentException exception)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidBrand", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return CatalogResult.Validation(new CatalogError("Required", nameof(name), "Brand Name is required."));
            }

            var brand = await _store.GetBrandAsync(brandId, cancellationToken);
            if (brand is null)
            {
                return CatalogResult.NotFound("BrandNotFound");
            }

            if (await _store.BrandNameExistsAsync(name.Trim(), brandId, cancellationToken))
            {
                return CatalogResult.Conflict("BrandNameConflict", nameof(name), "The Brand Name is already used.");
            }

            try
            {
                brand.UpdateName(name);
                return await _store.SaveBrandAsync(brand, cancellationToken);
            }
            catch (ArgumentException exception)
            {
                return CatalogResult.Validation(new CatalogError("InvalidBrand", null, exception.Message));
            }
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default)
    {
        try
        {
            var brand = await _store.GetBrandAsync(brandId, cancellationToken);
            if (brand is null || brand.IsDeleted)
            {
                return CatalogResult.NotFound("BrandNotFound");
            }

            if (await _store.BrandHasProductsAsync(brandId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "BrandInUse",
                    nameof(brandId),
                    "This Brand cannot be deleted because it is referenced by one or more products.");
            }

            brand.SoftDelete(DateTimeOffset.UtcNow);
            return await _store.SaveBrandAsync(brand, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.ListBrandsAsync(cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogBrandResult>>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var normalizedCriteria = criteria.Sku is null
                ? criteria
                : criteria with { Sku = criteria.Sku.Trim() };

            var result = await _store.SearchAsync(normalizedCriteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogProductResult>>(CatalogOutcome.Cancelled);
        }
    }

    private static CatalogResult<T> MapNonSuccessResult<T>(CatalogResult persistenceResult)
    {
        return persistenceResult.Outcome switch
        {
            CatalogOutcome.ValidationFailed => new CatalogResult<T>(CatalogOutcome.ValidationFailed, default, persistenceResult.Errors),
            CatalogOutcome.Conflict => new CatalogResult<T>(CatalogOutcome.Conflict, default, persistenceResult.Errors),
            CatalogOutcome.NotFound => new CatalogResult<T>(CatalogOutcome.NotFound, default, persistenceResult.Errors),
            CatalogOutcome.Cancelled => new CatalogResult<T>(CatalogOutcome.Cancelled, default, persistenceResult.Errors),
            _ => new CatalogResult<T>(
                CatalogOutcome.Failure,
                default,
                persistenceResult.Errors is { Count: > 0 }
                    ? persistenceResult.Errors
                    : [new CatalogError("CatalogPersistenceFailure")])
        };
    }

    private static CatalogResult<T> EnsureSucceededHasValue<T>(CatalogResult<T> result)
    {
        if (result.Outcome == CatalogOutcome.Succeeded && result.Value is null)
        {
            return CatalogResult<T>.Failure("CatalogPersistenceFailure");
        }

        return result;
    }

    private async Task<string> ResolveUniqueSkuAsync(
        string? suppliedSku,
        ISet<string>? reservedSkus,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(suppliedSku))
        {
            return suppliedSku.Trim();
        }

        string candidate = string.Empty;
        for (var attempt = 0; attempt < MaxSkuGenerationAttempts; attempt++)
        {
            candidate = RandomNumberGenerator.GetString(GeneratedSkuAlphabet, GeneratedSkuLength);
            if (reservedSkus is not null && reservedSkus.Contains(candidate))
            {
                continue;
            }

            if (!await _store.SkuExistsAsync(candidate, null, cancellationToken))
            {
                return candidate;
            }
        }

        return candidate;
    }
}
