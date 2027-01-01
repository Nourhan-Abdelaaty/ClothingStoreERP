using ClothingStoreERP.Domain.Catalog;

namespace ClothingStoreERP.Application.Catalog;

public enum CatalogOutcome
{
    Succeeded,
    ValidationFailed,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public sealed record CatalogError(string Code, string? Field = null, string? Message = null);

public sealed record CatalogResult(CatalogOutcome Outcome, IReadOnlyList<CatalogError>? Errors = null)
{
    public static CatalogResult Success() => new(CatalogOutcome.Succeeded);

    public static CatalogResult Validation(params CatalogError[] errors) =>
        new(CatalogOutcome.ValidationFailed, errors);

    public static CatalogResult Conflict(string code, string? field = null, string? message = null) =>
        new(CatalogOutcome.Conflict, [new CatalogError(code, field, message)]);

    public static CatalogResult NotFound(string code) =>
        new(CatalogOutcome.NotFound, [new CatalogError(code)]);

    public static CatalogResult Failure(string code) =>
        new(CatalogOutcome.Failure, [new CatalogError(code)]);
}

public sealed record CatalogResult<T>(CatalogOutcome Outcome, T? Value = default, IReadOnlyList<CatalogError>? Errors = null)
{
    public static CatalogResult<T> Success(T value) => new(CatalogOutcome.Succeeded, value);

    public static CatalogResult<T> Validation(params CatalogError[] errors) =>
        new(CatalogOutcome.ValidationFailed, default, errors);

    public static CatalogResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(CatalogOutcome.Conflict, default, [new CatalogError(code, field, message)]);

    public static CatalogResult<T> NotFound(string code) =>
        new(CatalogOutcome.NotFound, default, [new CatalogError(code)]);

    public static CatalogResult<T> Failure(string code) =>
        new(CatalogOutcome.Failure, default, [new CatalogError(code)]);
}

public sealed record CreateVariantInput(
    string? Sku,
    decimal SellingPrice,
    string? Barcode = null,
    string? Size = null,
    string? Color = null,
    Guid? BaseUnitId = null,
    decimal? DefaultPurchasePrice = null,
    string? ImagePath = null);

public sealed record CreateProductInput(
    string Name,
    Guid CategoryId,
    string? Description,
    Guid? BrandId,
    IReadOnlyList<CreateVariantInput> InitialVariants,
    string? ImagePath = null);

public sealed record UpdateProductInput(
    Guid ProductId,
    string Name,
    Guid CategoryId,
    string? Description,
    Guid? BrandId,
    bool UpdateImage = false,
    string? ImagePath = null);

public sealed record CatalogVariantInput(
    string Sku,
    decimal SellingPrice,
    string? Barcode,
    string? Size,
    string? Color);

public sealed record UpdateVariantInput(
    Guid ProductId,
    Guid VariantId,
    string Sku,
    decimal SellingPrice,
    string? Barcode,
    string? Size,
    string? Color,
    bool UpdateDefaultPurchasePrice = false,
    decimal? DefaultPurchasePrice = null,
    bool UpdateImage = false,
    string? ImagePath = null);

public sealed record CatalogSearchCriteria(
    string? Name,
    string? Description,
    string? Size,
    string? Color,
    string? Sku,
    string? Barcode,
    Guid? CategoryId,
    Guid? BrandId,
    bool IncludeInactive = false);

public sealed record CatalogPagedSearchResult(
    IReadOnlyList<CatalogProductResult> Items,
    int TotalCount,
    int PageNumber,
    int PageSize,
    int ActiveProductsCount,
    int InactiveProductsCount,
    int TotalVariantsCount);

public sealed record CatalogVariantResult(
    Guid Id,
    string Sku,
    decimal SellingPrice,
    string? Barcode,
    string? Size,
    string? Color,
    bool IsActive,
    decimal? DefaultPurchasePrice = null,
    string? ImagePath = null,
    decimal? QuantityOnHand = null,
    decimal? CurrentUnitCost = null);

public sealed record CatalogProductResult(
    Guid Id,
    string Name,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    Guid? BrandId,
    string? BrandName,
    bool IsActive,
    IReadOnlyList<CatalogVariantResult> Variants,
    string? CategoryPath = null,
    string? ImagePath = null,
    decimal? TotalQuantityOnHand = null)
{
    public string CategoryDisplayPath => string.IsNullOrWhiteSpace(CategoryPath) ? CategoryName : CategoryPath;
}

public sealed record CatalogVariantDetailResult(
    Guid Id,
    Guid ProductId,
    string ProductName,
    bool ProductIsActive,
    string Sku,
    decimal SellingPrice,
    string? Barcode,
    string? Size,
    string? Color,
    bool IsActive,
    decimal? DefaultPurchasePrice = null,
    string? ImagePath = null,
    string? ProductImagePath = null,
    decimal? QuantityOnHand = null,
    decimal? CurrentUnitCost = null);

public sealed record CatalogCategoryResult(
    Guid Id,
    string Name,
    Guid? ParentCategoryId,
    string? ParentCategoryName,
    string? FullPath = null)
{
    public string DisplayPath => string.IsNullOrWhiteSpace(FullPath) ? Name : FullPath;
}

public sealed record CatalogBrandResult(
    Guid Id,
    string Name);

public sealed record CatalogProductMatchResult(
    Guid Id,
    string Name,
    Guid CategoryId,
    string CategoryDisplayPath,
    Guid? BrandId,
    string? BrandName);

public sealed record UnitOfMeasureResult(
    Guid Id,
    string Name,
    string? Symbol,
    bool AllowFractions,
    bool IsActive);

public sealed record CreateUnitOfMeasureInput(
    string Name,
    string? Symbol = null,
    bool AllowFractions = false);

public sealed record UpdateUnitOfMeasureInput(
    Guid UnitOfMeasureId,
    string Name,
    string? Symbol,
    bool AllowFractions);

public sealed record ProductVariantUnitResult(
    Guid Id,
    Guid ProductVariantId,
    Guid UnitOfMeasureId,
    string UnitName,
    string? UnitSymbol,
    bool AllowFractions,
    decimal ConversionFactor,
    decimal SellingPrice,
    string? Barcode,
    bool IsBaseUnit,
    bool IsDefaultSalesUnit,
    bool IsDefaultPurchaseUnit,
    bool IsActive);

public sealed record CreateProductVariantUnitInput(
    Guid ProductVariantId,
    Guid UnitOfMeasureId,
    decimal ConversionFactor,
    decimal SellingPrice,
    string? Barcode = null,
    bool IsBaseUnit = false,
    bool IsDefaultSalesUnit = false,
    bool IsDefaultPurchaseUnit = false);

public sealed record UpdateProductVariantUnitInput(
    Guid VariantUnitId,
    decimal ConversionFactor,
    decimal SellingPrice,
    string? Barcode = null,
    bool IsDefaultSalesUnit = false,
    bool IsDefaultPurchaseUnit = false);

public interface ICatalogStore
{
    Task<bool> SkuExistsAsync(string sku, Guid? excludingVariantId, CancellationToken cancellationToken);
    Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingVariantId, CancellationToken cancellationToken);
    Task<bool> VariantUnitBarcodeExistsAsync(string barcode, Guid? excludingVariantUnitId, CancellationToken cancellationToken);
    Task<bool> UnitOfMeasureNameExistsAsync(string name, Guid? excludingUnitId, CancellationToken cancellationToken);
    Task<bool> ProductVariantUnitExistsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken);
    Task<bool> IsVariantUnitUsedInTransactionsAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken);
    Task<bool> IsUnitOfMeasureUsedAsync(Guid unitOfMeasureId, CancellationToken cancellationToken);
    Task<bool> IsUnitOfMeasureUsedWithFractionsAsync(Guid unitOfMeasureId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<bool> CategoryNameExistsAsync(string name, Guid? parentCategoryId, Guid? excludingCategoryId, CancellationToken cancellationToken);
    Task<bool> BrandNameExistsAsync(string name, Guid? excludingBrandId, CancellationToken cancellationToken);
    Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<bool> CategoryHasSubcategoriesAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<bool> BrandHasProductsAsync(Guid brandId, CancellationToken cancellationToken);
    Task<bool> ProductNameExistsAsync(string name, Guid categoryId, Guid? brandId, Guid? excludingProductId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<CatalogProductMatchResult?> FindProductByNameAsync(string name, Guid categoryId, Guid? brandId, CancellationToken cancellationToken) =>
        Task.FromResult<CatalogProductMatchResult?>(null);

    Task<Category?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<Brand?> GetBrandAsync(Guid brandId, CancellationToken cancellationToken);
    Task<Product?> GetProductAsync(Guid productId, CancellationToken cancellationToken);
    Task<ProductVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);
    Task<UnitOfMeasure?> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken);
    Task<ProductVariantUnit?> GetVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken);
    Task<ProductVariantUnit?> GetVariantUnitByVariantAndUnitAsync(Guid productVariantId, Guid unitOfMeasureId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductVariantUnit>> GetVariantUnitsForUpdateAsync(Guid productVariantId, CancellationToken cancellationToken);

    Task<CatalogResult<CatalogProductResult>> GetProductDetailsAsync(Guid productId, CancellationToken cancellationToken);
    Task<CatalogResult<CatalogVariantDetailResult>> GetVariantDetailsAsync(Guid productId, Guid variantId, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsBatchAsync(IReadOnlyCollection<Guid> productVariantIds, bool includeInactive, CancellationToken cancellationToken)
        => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));

    Task<CatalogResult> CreateProductAsync(Product product, CancellationToken cancellationToken);
    Task<CatalogResult> CreateProductAsync(Product product, IReadOnlyList<ProductVariantUnit> baseUnits, CancellationToken cancellationToken);
    Task<CatalogResult> SaveProductAsync(Product product, CancellationToken cancellationToken);
    Task<CatalogResult> AddVariantWithBaseUnitAsync(Product product, ProductVariantUnit baseUnit, CancellationToken cancellationToken);
    Task<CatalogResult> SaveCategoryAsync(Category category, CancellationToken cancellationToken);
    Task<CatalogResult> SaveBrandAsync(Brand brand, CancellationToken cancellationToken);
    Task<CatalogResult> SaveUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken);
    Task<CatalogResult> DeleteUnitOfMeasureAsync(UnitOfMeasure unitOfMeasure, CancellationToken cancellationToken);
    Task<CatalogResult> SaveVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken);
    Task<CatalogResult> SaveVariantUnitWithDefaultsAsync(
        ProductVariantUnit variantUnit,
        IReadOnlyList<ProductVariantUnit> unitsToUpdate,
        ProductVariant? baseVariantToSync,
        CancellationToken cancellationToken) =>
        SaveVariantUnitAsync(variantUnit, cancellationToken);
    Task<CatalogResult> DeleteVariantUnitAsync(ProductVariantUnit variantUnit, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken);
    Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(CatalogSearchCriteria criteria, int pageNumber, int pageSize, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Paged catalog search is not implemented by this store.");
}

public interface ICatalogUseCases
{
    Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default);
    Task<CatalogResult<CatalogProductMatchResult?>> FindProductByNameAsync(string name, Guid categoryId, Guid? brandId, CancellationToken cancellationToken = default) =>
        Task.FromResult(CatalogResult<CatalogProductMatchResult?>.Success(null));
    Task<CatalogResult> UpdateProductAsync(UpdateProductInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult> ActivateProductAsync(Guid productId, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeactivateProductAsync(Guid productId, CancellationToken cancellationToken = default);

    Task<CatalogResult<Guid>> AddVariantAsync(Guid productId, CreateVariantInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult<CatalogVariantDetailResult>> GetVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default);
    Task<CatalogResult> UpdateVariantAsync(UpdateVariantInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult> ActivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeactivateVariantAsync(Guid productId, Guid variantId, CancellationToken cancellationToken = default);

    Task<CatalogResult<Guid>> CreateCategoryAsync(string name, Guid? parentCategoryId = null, CancellationToken cancellationToken = default);
    Task<CatalogResult> UpdateCategoryNameAsync(Guid categoryId, string name, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default);
    Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken = default);
    Task<CatalogResult<Guid>> CreateBrandAsync(string name, CancellationToken cancellationToken = default);
    Task<CatalogResult> UpdateBrandNameAsync(Guid brandId, string name, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeleteBrandAsync(Guid brandId, CancellationToken cancellationToken = default);
    Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken = default);

    Task<CatalogResult<Guid>> CreateUnitOfMeasureAsync(CreateUnitOfMeasureInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult<UnitOfMeasureResult>> GetUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default);
    Task<CatalogResult> UpdateUnitOfMeasureAsync(UpdateUnitOfMeasureInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeleteUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default);
    Task<CatalogResult> ActivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeactivateUnitOfMeasureAsync(Guid unitOfMeasureId, CancellationToken cancellationToken = default);
    Task<CatalogResult<IReadOnlyList<UnitOfMeasureResult>>> ListUnitsOfMeasureAsync(bool includeInactive = false, CancellationToken cancellationToken = default);

    Task<CatalogResult<Guid>> AddVariantUnitAsync(CreateProductVariantUnitInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult> UpdateVariantUnitAsync(UpdateProductVariantUnitInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult> ActivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeactivateVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default);
    Task<CatalogResult> DeleteVariantUnitAsync(Guid variantUnitId, CancellationToken cancellationToken = default);
    Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsAsync(Guid productVariantId, bool includeInactive = false, CancellationToken cancellationToken = default);
    Task<CatalogResult<IReadOnlyList<ProductVariantUnitResult>>> ListVariantUnitsBatchAsync(IReadOnlyCollection<Guid> productVariantIds, bool includeInactive = false, CancellationToken cancellationToken = default)
        => Task.FromResult(CatalogResult<IReadOnlyList<ProductVariantUnitResult>>.Success([]));

    Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default);
    Task<CatalogResult<CatalogPagedSearchResult>> SearchPagedAsync(CatalogSearchCriteria criteria, int pageNumber, int pageSize, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Paged catalog search is not implemented by this service.");
}
