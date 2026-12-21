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
    string? Color = null);

public sealed record CreateProductInput(
    string Name,
    Guid CategoryId,
    string? Description,
    Guid? BrandId,
    IReadOnlyList<CreateVariantInput> InitialVariants);

public sealed record UpdateProductInput(
    Guid ProductId,
    string Name,
    Guid CategoryId,
    string? Description,
    Guid? BrandId);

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
    string? Color);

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

public sealed record CatalogVariantResult(
    Guid Id,
    string Sku,
    decimal SellingPrice,
    string? Barcode,
    string? Size,
    string? Color,
    bool IsActive);

public sealed record CatalogProductResult(
    Guid Id,
    string Name,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    Guid? BrandId,
    string? BrandName,
    bool IsActive,
    IReadOnlyList<CatalogVariantResult> Variants);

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
    bool IsActive);

public sealed record CatalogCategoryResult(
    Guid Id,
    string Name,
    Guid? ParentCategoryId,
    string? ParentCategoryName);

public sealed record CatalogBrandResult(
    Guid Id,
    string Name);

public interface ICatalogStore
{
    Task<bool> SkuExistsAsync(string sku, Guid? excludingVariantId, CancellationToken cancellationToken);
    Task<bool> BarcodeExistsAsync(string barcode, Guid? excludingVariantId, CancellationToken cancellationToken);
    Task<bool> CategoryNameExistsAsync(string name, Guid? excludingCategoryId, CancellationToken cancellationToken);
    Task<bool> BrandNameExistsAsync(string name, Guid? excludingBrandId, CancellationToken cancellationToken);
    Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<bool> CategoryHasSubcategoriesAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<bool> BrandHasProductsAsync(Guid brandId, CancellationToken cancellationToken);

    Task<Category?> GetCategoryAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<Brand?> GetBrandAsync(Guid brandId, CancellationToken cancellationToken);
    Task<Product?> GetProductAsync(Guid productId, CancellationToken cancellationToken);
    Task<ProductVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);

    Task<CatalogResult<CatalogProductResult>> GetProductDetailsAsync(Guid productId, CancellationToken cancellationToken);
    Task<CatalogResult<CatalogVariantDetailResult>> GetVariantDetailsAsync(Guid productId, Guid variantId, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogCategoryResult>>> ListCategoriesAsync(CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogBrandResult>>> ListBrandsAsync(CancellationToken cancellationToken);

    Task<CatalogResult> CreateProductAsync(Product product, CancellationToken cancellationToken);
    Task<CatalogResult> SaveProductAsync(Product product, CancellationToken cancellationToken);
    Task<CatalogResult> SaveCategoryAsync(Category category, CancellationToken cancellationToken);
    Task<CatalogResult> SaveBrandAsync(Brand brand, CancellationToken cancellationToken);
    Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken);
}

public interface ICatalogUseCases
{
    Task<CatalogResult<Guid>> CreateProductAsync(CreateProductInput input, CancellationToken cancellationToken = default);
    Task<CatalogResult<CatalogProductResult>> GetProductAsync(Guid productId, CancellationToken cancellationToken = default);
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

    Task<CatalogResult<IReadOnlyList<CatalogProductResult>>> SearchAsync(CatalogSearchCriteria criteria, CancellationToken cancellationToken = default);
}
