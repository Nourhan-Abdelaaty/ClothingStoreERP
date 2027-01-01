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
            else if (await _store.ProductNameExistsAsync(input.Name, input.CategoryId, input.BrandId, null, cancellationToken))
            {
                errors.Add(new CatalogError("ProductNameConflict", nameof(input.Name), "A Product with the same Name, Category, and Brand already exists."));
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
            var baseUnits = new List<ProductVariantUnit>();
            var unitCache = new Dictionary<Guid, UnitOfMeasure?>();

            if (input.InitialVariants is not null)
            {
                for (var variantIndex = 0; variantIndex < input.InitialVariants.Count; variantIndex++)
                {
                    var variantInput = input.InitialVariants[variantIndex];
                    ArgumentNullException.ThrowIfNull(variantInput);
                    string FieldKey(string field) =>
                        variantIndex == 0 ? field : $"AdditionalVariants[{variantIndex - 1}].{field}";

                    var sku = await ResolveUniqueSkuAsync(variantInput.Sku, skuKeys, cancellationToken);
                    if (!skuKeys.Add(sku.Trim()))
                    {
                        errors.Add(new CatalogError("DuplicateSku", FieldKey(nameof(variantInput.Sku)), "Duplicate SKUs are not allowed within the initial Variants."));
                    }

                    if (!string.IsNullOrWhiteSpace(variantInput.Sku) && await _store.SkuExistsAsync(sku, null, cancellationToken))
                    {
                        errors.Add(new CatalogError("SkuConflict", FieldKey(nameof(variantInput.Sku)), "The SKU is already used in the catalog."));
                    }

                    string? trimmedBarcode = null;
                    if (variantInput.Barcode is not null)
                    {
                        if (string.IsNullOrWhiteSpace(variantInput.Barcode))
                        {
                            errors.Add(new CatalogError("InvalidBarcode", FieldKey(nameof(variantInput.Barcode)), "A Barcode cannot be blank."));
                        }
                        else
                        {
                            trimmedBarcode = variantInput.Barcode.Trim();
                            if (!barcodes.Add(trimmedBarcode))
                            {
                                errors.Add(new CatalogError("DuplicateBarcode", FieldKey(nameof(variantInput.Barcode)), "Duplicate Barcodes are not allowed within the initial Variants."));
                            }
                            else if (await _store.BarcodeExistsAsync(trimmedBarcode, null, cancellationToken)
                                || await _store.VariantUnitBarcodeExistsAsync(trimmedBarcode, null, cancellationToken))
                            {
                                errors.Add(new CatalogError("BarcodeConflict", FieldKey(nameof(variantInput.Barcode)), "The Barcode is already assigned to another Variant or unit."));
                            }
                        }
                    }

                    Guid? validatedBaseUnitId = null;
                    if (!variantInput.BaseUnitId.HasValue || variantInput.BaseUnitId.Value == Guid.Empty)
                    {
                        errors.Add(new CatalogError("Required", FieldKey(nameof(variantInput.BaseUnitId)), "A base unit of measure is required."));
                    }
                    else
                    {
                        var baseUnitId = variantInput.BaseUnitId.Value;
                        if (!unitCache.TryGetValue(baseUnitId, out var unit))
                        {
                            unit = await _store.GetUnitOfMeasureAsync(baseUnitId, cancellationToken);
                            unitCache[baseUnitId] = unit;
                        }

                        if (unit is null || !unit.IsActive)
                        {
                            errors.Add(new CatalogError("UnitNotFound", FieldKey(nameof(variantInput.BaseUnitId)), "The selected unit of measure was not found."));
                        }
                        else
                        {
                            validatedBaseUnitId = baseUnitId;
                        }
                    }

                    try
                    {
                        var variant = ProductVariant.Create(
                            sku,
                            variantInput.SellingPrice,
                            trimmedBarcode,
                            variantInput.Size,
                            variantInput.Color,
                            variantInput.DefaultPurchasePrice,
                            variantInput.ImagePath);
                        variants.Add(variant);

                        if (validatedBaseUnitId.HasValue)
                        {
                            baseUnits.Add(ProductVariantUnit.Create(
                                variant.Id,
                                validatedBaseUnitId.Value,
                                conversionFactor: 1m,
                                sellingPrice: variant.SellingPrice,
                                barcode: null,
                                isBaseUnit: true,
                                isDefaultSalesUnit: true,
                                isDefaultPurchaseUnit: true));
                        }
                    }
                    catch (Exception exception) when (exception is ArgumentException or ArgumentOutOfRangeException)
                    {
                        var field = exception is ArgumentException argEx && !string.IsNullOrWhiteSpace(argEx.ParamName)
                            ? FieldKey(char.ToUpperInvariant(argEx.ParamName[0]) + argEx.ParamName[1..])
                            : null;
                        errors.Add(new CatalogError("InvalidVariant", field, exception.Message));
                    }
                }
            }

            if (errors.Count > 0)
            {
                if (errors.All(error => error.Code is "ProductNameConflict" or "SkuConflict" or "BarcodeConflict" or "DuplicateSku" or "DuplicateBarcode"))
                {
                    return new CatalogResult<Guid>(CatalogOutcome.Conflict, default, errors);
                }

                return CatalogResult<Guid>.Validation(errors.ToArray());
            }

            try
            {
                var product = Product.Create(input.Name, category!, variants, input.Description, brand, input.ImagePath);
                var persistenceResult = baseUnits.Count > 0
                    ? await _store.CreateProductAsync(product, baseUnits, cancellationToken)
                    : await _store.CreateProductAsync(product, cancellationToken);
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

    public async Task<CatalogResult<CatalogProductMatchResult?>> FindProductByNameAsync(string name, Guid categoryId, Guid? brandId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return CatalogResult<CatalogProductMatchResult?>.Success(null);
            }

            var match = await _store.FindProductByNameAsync(name.Trim(), categoryId, brandId, cancellationToken);
            return CatalogResult<CatalogProductMatchResult?>.Success(match);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogProductMatchResult?>(CatalogOutcome.Cancelled);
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

            if (await _store.ProductNameExistsAsync(input.Name, input.CategoryId, input.BrandId, product.Id, cancellationToken))
            {
                return CatalogResult.Conflict("ProductNameConflict", nameof(input.Name), "A Product with the same Name, Category, and Brand already exists.");
            }

            try
            {
                product.UpdateDetails(input.Name, category!, input.Description, brand);
                if (input.UpdateImage)
                {
                    product.SetImage(input.ImagePath);
                }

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

            string? trimmedBarcode = null;
            if (input.Barcode is not null)
            {
                if (string.IsNullOrWhiteSpace(input.Barcode))
                {
                    return CatalogResult<Guid>.Validation(new CatalogError("InvalidBarcode", nameof(input.Barcode), "A Barcode cannot be blank."));
                }

                trimmedBarcode = input.Barcode.Trim();
                if (await _store.BarcodeExistsAsync(trimmedBarcode, null, cancellationToken)
                    || await _store.VariantUnitBarcodeExistsAsync(trimmedBarcode, null, cancellationToken))
                {
                    return CatalogResult<Guid>.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned to another Variant or unit.");
                }
            }

            if (!input.BaseUnitId.HasValue || input.BaseUnitId.Value == Guid.Empty)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("Required", nameof(input.BaseUnitId), "A base unit of measure is required."));
            }

            var unit = await _store.GetUnitOfMeasureAsync(input.BaseUnitId.Value, cancellationToken);
            if (unit is null || !unit.IsActive)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("UnitNotFound", nameof(input.BaseUnitId), "The selected unit of measure was not found."));
            }

            try
            {
                var variant = ProductVariant.Create(
                    sku,
                    input.SellingPrice,
                    trimmedBarcode,
                    input.Size,
                    input.Color,
                    input.DefaultPurchasePrice,
                    input.ImagePath);
                product.AddVariant(variant);

                CatalogResult persistenceResult;
                if (input.BaseUnitId.HasValue)
                {
                    var baseUnit = ProductVariantUnit.Create(
                        variant.Id,
                        input.BaseUnitId.Value,
                        conversionFactor: 1m,
                        sellingPrice: variant.SellingPrice,
                        barcode: null,
                        isBaseUnit: true,
                        isDefaultSalesUnit: true,
                        isDefaultPurchaseUnit: true);
                    persistenceResult = await _store.AddVariantWithBaseUnitAsync(product, baseUnit, cancellationToken);
                }
                else
                {
                    persistenceResult = await _store.SaveProductAsync(product, cancellationToken);
                }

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

            string? trimmedBarcode = null;
            if (input.Barcode is not null)
            {
                if (string.IsNullOrWhiteSpace(input.Barcode))
                {
                    return CatalogResult.Validation(new CatalogError("InvalidBarcode", nameof(input.Barcode), "A Barcode cannot be blank."));
                }

                trimmedBarcode = input.Barcode.Trim();
                if (await _store.BarcodeExistsAsync(trimmedBarcode, input.VariantId, cancellationToken)
                    || await _store.VariantUnitBarcodeExistsAsync(trimmedBarcode, null, cancellationToken))
                {
                    return CatalogResult.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned to another Variant or unit.");
                }
            }

            try
            {
                product.ChangeVariantSku(input.VariantId, input.Sku);
                variant.ChangeSellingPrice(input.SellingPrice);
                if (input.UpdateDefaultPurchasePrice)
                {
                    variant.ChangeDefaultPurchasePrice(input.DefaultPurchasePrice);
                }

                if (input.UpdateImage)
                {
                    variant.SetImage(input.ImagePath);
                }

                variant.UpdateFixedFields(input.Size, input.Color);
                if (trimmedBarcode is null)
                {
                    variant.RemoveBarcode();
                }
                else
                {
                    variant.ReplaceBarcode(trimmedBarcode);
                }

                // Keep the base unit's selling price strictly in sync with ProductVariant.SellingPrice
                // so POS and catalog pricing never drift.
                var variantUnits = await _store.GetVariantUnitsForUpdateAsync(variant.Id, cancellationToken);
                var baseUnit = variantUnits.FirstOrDefault(u => u.IsBaseUnit);
                if (baseUnit is not null && baseUnit.SellingPrice != input.SellingPrice)
                {
                    baseUnit.ChangeSellingPrice(input.SellingPrice);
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

            if (await _store.CategoryNameExistsAsync(name.Trim(), parentCategoryId, null, cancellationToken))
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

            if (await _store.CategoryNameExistsAsync(name.Trim(), category.Parent?.Id, categoryId, cancellationToken))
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
            var normalizedCriteria = NormalizeSearchCriteria(criteria);
            var result = await _store.SearchAsync(normalizedCriteria, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<CatalogProductResult>>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(
        CatalogSearchCriteria criteria,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var safePageNumber = pageNumber < 1 ? 1 : pageNumber;
            var safePageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);
            var normalizedCriteria = NormalizeSearchCriteria(criteria);
            var result = await _store.SearchPagedAsync(normalizedCriteria, safePageNumber, safePageSize, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<CatalogPagedSearchResult>(CatalogOutcome.Cancelled);
        }
    }

    private static CatalogSearchCriteria NormalizeSearchCriteria(CatalogSearchCriteria criteria)
    {
        var normalizedSku = criteria.Sku is null ? null : criteria.Sku.Trim();
        var normalizedBarcode = criteria.Barcode is null ? null : criteria.Barcode.Trim();
        return criteria with
        {
            Sku = normalizedSku,
            Barcode = normalizedBarcode
        };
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

    public async Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            if (string.IsNullOrWhiteSpace(input.Name))
            {
                return CatalogResult<Guid>.Validation(new CatalogError("Required", nameof(input.Name), "Unit name is required."));
            }

            if (await _store.UnitOfMeasureNameExistsAsync(input.Name, null, cancellationToken))
            {
                return CatalogResult<Guid>.Conflict("UnitNameConflict", nameof(input.Name), "A unit of measure with this name already exists.");
            }

            UnitOfMeasure unit;
            try
            {
                unit = UnitOfMeasure.Create(input.Name, input.Symbol, input.AllowFractions);
            }
            catch (ArgumentException ex)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidUnit", null, ex.Message));
            }

            var result = await _store.SaveUnitOfMeasureAsync(unit, cancellationToken);
            return result.Outcome == CatalogOutcome.Succeeded
                ? CatalogResult<Guid>.Success(unit.Id)
                : MapNonSuccessResult<Guid>(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default)
    {
        try
        {
            var unit = await _store.GetUnitOfMeasureAsync(unitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult<UnitOfMeasureResult>.NotFound("UnitNotFound");
            }

            return CatalogResult<UnitOfMeasureResult>.Success(new UnitOfMeasureResult(
                unit.Id,
                unit.Name,
                unit.Symbol,
                unit.AllowFractions,
                unit.IsActive));
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<UnitOfMeasureResult>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default)
    {
        try
        {
            var unit = await _store.GetUnitOfMeasureAsync(unitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult.NotFound("UnitNotFound");
            }

            if (await _store.IsUnitOfMeasureUsedAsync(unitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "UnitInUse",
                    null,
                    "Cannot delete a unit of measure that is already assigned or used.");
            }

            return await _store.DeleteUnitOfMeasureAsync(unit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var unit = await _store.GetUnitOfMeasureAsync(input.UnitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult.NotFound("UnitNotFound");
            }

            if (string.IsNullOrWhiteSpace(input.Name))
            {
                return CatalogResult.Validation(new CatalogError("Required", nameof(input.Name), "Unit name is required."));
            }

            if (await _store.UnitOfMeasureNameExistsAsync(input.Name, input.UnitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict("UnitNameConflict", nameof(input.Name), "A unit of measure with this name already exists.");
            }

            if (unit.AllowFractions && !input.AllowFractions
                && await _store.IsUnitOfMeasureUsedWithFractionsAsync(input.UnitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "UnitFractionsInUse",
                    nameof(input.AllowFractions),
                    "Cannot disable fractional quantities for a unit that already has fractional transactions.");
            }

            try
            {
                unit.Update(input.Name, input.Symbol, input.AllowFractions);
            }
            catch (ArgumentException ex)
            {
                return CatalogResult.Validation(new CatalogError("InvalidUnit", null, ex.Message));
            }

            return await _store.SaveUnitOfMeasureAsync(unit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default)
    {
        try
        {
            var unit = await _store.GetUnitOfMeasureAsync(unitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult.NotFound("UnitNotFound");
            }

            unit.Activate();
            return await _store.SaveUnitOfMeasureAsync(unit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default)
    {
        try
        {
            var unit = await _store.GetUnitOfMeasureAsync(unitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult.NotFound("UnitNotFound");
            }

            if (await _store.IsUnitOfMeasureUsedAsync(unitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "UnitCannotDeactivateInUse",
                    null,
                    "Cannot deactivate a unit of measure that is already assigned or used.");
            }

            unit.Deactivate();
            return await _store.SaveUnitOfMeasureAsync(unit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.ListUnitsOfMeasureAsync(includeInactive, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<UnitOfMeasureResult>>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var variant = await _store.GetVariantAsync(input.ProductVariantId, cancellationToken);
            if (variant is null)
            {
                return CatalogResult<Guid>.NotFound("VariantNotFound");
            }

            var unit = await _store.GetUnitOfMeasureAsync(input.UnitOfMeasureId, cancellationToken);
            if (unit is null)
            {
                return CatalogResult<Guid>.NotFound("UnitNotFound");
            }

            if (await _store.ProductVariantUnitExistsAsync(input.ProductVariantId, input.UnitOfMeasureId, cancellationToken))
            {
                return CatalogResult<Guid>.Conflict("VariantUnitConflict", nameof(input.UnitOfMeasureId), "This unit is already assigned to the variant.");
            }

            if (!string.IsNullOrWhiteSpace(input.Barcode))
            {
                var trimmedBarcode = input.Barcode.Trim();
                if (await _store.BarcodeExistsAsync(trimmedBarcode, null, cancellationToken)
                    || await _store.VariantUnitBarcodeExistsAsync(trimmedBarcode, null, cancellationToken))
                {
                    return CatalogResult<Guid>.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned.");
                }
            }

            ProductVariantUnit variantUnit;
            try
            {
                variantUnit = ProductVariantUnit.Create(
                    input.ProductVariantId,
                    input.UnitOfMeasureId,
                    input.ConversionFactor,
                    input.SellingPrice,
                    input.Barcode,
                    input.IsBaseUnit,
                    input.IsDefaultSalesUnit,
                    input.IsDefaultPurchaseUnit);
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                return CatalogResult<Guid>.Validation(new CatalogError("InvalidVariantUnit", null, ex.Message));
            }

            var existingUnits = await _store.GetVariantUnitsForUpdateAsync(input.ProductVariantId, cancellationToken);
            if (input.IsBaseUnit && existingUnits.Any(existing => existing.IsBaseUnit))
            {
                return CatalogResult<Guid>.Conflict("BaseUnitAlreadyExists", nameof(input.IsBaseUnit), "This variant already has a base unit.");
            }

            var unitsToUpdate = new List<ProductVariantUnit>();
            foreach (var existing in existingUnits)
            {
                var clearSales = input.IsDefaultSalesUnit && existing.IsDefaultSalesUnit;
                var clearPurchase = input.IsDefaultPurchaseUnit && existing.IsDefaultPurchaseUnit;
                if (clearSales || clearPurchase)
                {
                    existing.SetDefaults(
                        clearSales ? false : existing.IsDefaultSalesUnit,
                        clearPurchase ? false : existing.IsDefaultPurchaseUnit);
                    unitsToUpdate.Add(existing);
                }
            }

            // Persist the new unit and cleared default flags atomically in a single transaction.
            var result = await _store.SaveVariantUnitWithDefaultsAsync(variantUnit, unitsToUpdate, baseVariantToSync: null, cancellationToken);
            if (result.Outcome != CatalogOutcome.Succeeded)
            {
                return MapNonSuccessResult<Guid>(result);
            }

            return CatalogResult<Guid>.Success(variantUnit.Id);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<Guid>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var variantUnit = await _store.GetVariantUnitAsync(input.VariantUnitId, cancellationToken);
            if (variantUnit is null)
            {
                return CatalogResult.NotFound("VariantUnitNotFound");
            }

            if (variantUnit.ConversionFactor != input.ConversionFactor
                && await _store.IsVariantUnitUsedInTransactionsAsync(variantUnit.ProductVariantId, variantUnit.UnitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "ConversionFactorLocked",
                    nameof(input.ConversionFactor),
                    "Cannot change the conversion factor of a unit that has already been used in invoices or returns.");
            }

            if (!string.IsNullOrWhiteSpace(input.Barcode))
            {
                var trimmedBarcode = input.Barcode.Trim();
                if (await _store.BarcodeExistsAsync(trimmedBarcode, null, cancellationToken)
                    || await _store.VariantUnitBarcodeExistsAsync(trimmedBarcode, variantUnit.Id, cancellationToken))
                {
                    return CatalogResult.Conflict("BarcodeConflict", nameof(input.Barcode), "The Barcode is already assigned.");
                }
            }

            try
            {
                variantUnit.Update(
                    input.ConversionFactor,
                    input.SellingPrice,
                    input.Barcode,
                    input.IsDefaultSalesUnit,
                    input.IsDefaultPurchaseUnit);
            }
            catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
            {
                return CatalogResult.Validation(new CatalogError("InvalidVariantUnit", null, ex.Message));
            }

            // Keep ProductVariant.SellingPrice strictly in sync when the base unit's price changes.
            ProductVariant? baseVariantToSync = null;
            if (variantUnit.IsBaseUnit)
            {
                var variant = await _store.GetVariantAsync(variantUnit.ProductVariantId, cancellationToken);
                if (variant is not null && variant.SellingPrice != input.SellingPrice)
                {
                    variant.ChangeSellingPrice(input.SellingPrice);
                    baseVariantToSync = variant;
                }
            }

            var unitsToUpdate = new List<ProductVariantUnit>();
            if (input.IsDefaultSalesUnit || input.IsDefaultPurchaseUnit)
            {
                var existingUnits = await _store.GetVariantUnitsForUpdateAsync(variantUnit.ProductVariantId, cancellationToken);
                foreach (var existing in existingUnits)
                {
                    if (existing.Id == variantUnit.Id)
                    {
                        continue;
                    }

                    var clearSales = input.IsDefaultSalesUnit && existing.IsDefaultSalesUnit;
                    var clearPurchase = input.IsDefaultPurchaseUnit && existing.IsDefaultPurchaseUnit;
                    if (clearSales || clearPurchase)
                    {
                        existing.SetDefaults(
                            clearSales ? false : existing.IsDefaultSalesUnit,
                            clearPurchase ? false : existing.IsDefaultPurchaseUnit);
                        unitsToUpdate.Add(existing);
                    }
                }
            }

            // Persist the updated unit, synced base variant price, and cleared default flags atomically.
            return await _store.SaveVariantUnitWithDefaultsAsync(variantUnit, unitsToUpdate, baseVariantToSync, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default)
    {
        try
        {
            var variantUnit = await _store.GetVariantUnitAsync(variantUnitId, cancellationToken);
            if (variantUnit is null)
            {
                return CatalogResult.NotFound("VariantUnitNotFound");
            }

            variantUnit.Activate();
            return await _store.SaveVariantUnitAsync(variantUnit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default)
    {
        try
        {
            var variantUnit = await _store.GetVariantUnitAsync(variantUnitId, cancellationToken);
            if (variantUnit is null)
            {
                return CatalogResult.NotFound("VariantUnitNotFound");
            }

            try
            {
                variantUnit.Deactivate();
            }
            catch (InvalidOperationException ex)
            {
                return CatalogResult.Validation(new CatalogError("CannotDeactivateBaseUnit", null, ex.Message));
            }

            return await _store.SaveVariantUnitAsync(variantUnit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default)
    {
        try
        {
            var variantUnit = await _store.GetVariantUnitAsync(variantUnitId, cancellationToken);
            if (variantUnit is null)
            {
                return CatalogResult.NotFound("VariantUnitNotFound");
            }

            if (variantUnit.IsBaseUnit)
            {
                return CatalogResult.Validation(new CatalogError(
                    "CannotDeleteBaseUnit",
                    null,
                    "The base unit of a Product Variant cannot be deleted."));
            }

            if (await _store.IsVariantUnitUsedInTransactionsAsync(variantUnit.ProductVariantId, variantUnit.UnitOfMeasureId, cancellationToken))
            {
                return CatalogResult.Conflict(
                    "VariantUnitInUse",
                    null,
                    "Cannot delete a variant unit that has already been used in invoices or returns.");
            }

            return await _store.DeleteVariantUnitAsync(variantUnit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(
        Guid productVariantId,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.ListVariantUnitsAsync(productVariantId, includeInactive, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<ProductVariantUnitResult>>(CatalogOutcome.Cancelled);
        }
    }

    public async Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsBatchAsync(
        IReadOnlyCollection<Guid> productVariantIds,
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        if (productVariantIds is null || productVariantIds.Count == 0)
        {
            return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]);
        }

        try
        {
            var distinctIds = productVariantIds.Where(id => id != Guid.Empty).Distinct().ToList();
            if (distinctIds.Count == 0)
            {
                return CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]);
            }

            var result = await _store.ListVariantUnitsBatchAsync(distinctIds, includeInactive, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return new CatalogResult<IReadOnlyList<ProductVariantUnitResult>>(CatalogOutcome.Cancelled);
        }
    }
}
