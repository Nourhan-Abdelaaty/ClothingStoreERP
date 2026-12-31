using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Http;

namespace ClothingStoreERP.Web.Models;

public sealed class CatalogSearchViewModel
{
    public const int DefaultPageSize = 20;

    public string? Name { get; set; }

    public string? Description { get; set; }

    public string? Size { get; set; }

    public string? Color { get; set; }

    public string? Sku { get; set; }

    public string? Barcode { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? BrandId { get; set; }

    public bool IncludeInactive { get; set; }

    public int PageNumber { get; set; } = 1;

    public int PageSize { get; set; } = DefaultPageSize;

    public int TotalCount { get; set; }

    public int ActiveProductsCount { get; set; }

    public int InactiveProductsCount { get; set; }

    public int TotalVariantsCount { get; set; }

    public IReadOnlyList<CatalogProductResult> Results { get; set; } = [];

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];

    public bool HasAdvancedFilters =>
        !string.IsNullOrWhiteSpace(Description)
        || !string.IsNullOrWhiteSpace(Sku)
        || !string.IsNullOrWhiteSpace(Barcode)
        || !string.IsNullOrWhiteSpace(Size)
        || !string.IsNullOrWhiteSpace(Color);

    public int ActiveAdvancedFilterCount =>
        (string.IsNullOrWhiteSpace(Description) ? 0 : 1)
        + (string.IsNullOrWhiteSpace(Sku) ? 0 : 1)
        + (string.IsNullOrWhiteSpace(Barcode) ? 0 : 1)
        + (string.IsNullOrWhiteSpace(Size) ? 0 : 1)
        + (string.IsNullOrWhiteSpace(Color) ? 0 : 1);

    public bool HasAnyFilter =>
        !string.IsNullOrWhiteSpace(Name)
        || CategoryId.HasValue
        || BrandId.HasValue
        || IncludeInactive
        || HasAdvancedFilters;
}

public sealed class InitialVariantInputViewModel
{
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Sku { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? SellingPrice { get; set; }

    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? DefaultPurchasePrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Barcode { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BaseUnitRequired))]
    public Guid? BaseUnitId { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Size { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Color { get; set; }

    public IFormFile? ImageFile { get; set; }
}

public sealed class CreateProductViewModel
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_NameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_CategoryRequired))]
    public Guid? CategoryId { get; set; }

    public Guid? BrandId { get; set; }

    public IFormFile? ImageFile { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? InitialSku { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? InitialSellingPrice { get; set; }

    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? InitialDefaultPurchasePrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? InitialBarcode { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? InitialSize { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? InitialColor { get; set; }

    public IFormFile? InitialImageFile { get; set; }

    public List<InitialVariantInputViewModel> AdditionalVariants { get; set; } = [];

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BaseUnitRequired))]
    public Guid? InitialBaseUnitId { get; set; }

    public IReadOnlyList<UnitOfMeasureResult> Units { get; set; } = [];
}

public sealed class EditProductViewModel
{
    public Guid ProductId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_NameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_CategoryRequired))]
    public Guid? CategoryId { get; set; }

    public Guid? BrandId { get; set; }

    public bool IsActive { get; set; }

    public string? CurrentImagePath { get; set; }

    public IFormFile? ImageFile { get; set; }

    public bool RemoveImage { get; set; }

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
}

public sealed class AddVariantViewModel
{
    public Guid ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public string? ProductImagePath { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Sku { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? SellingPrice { get; set; }

    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? DefaultPurchasePrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Barcode { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BaseUnitRequired))]
    public Guid? BaseUnitId { get; set; }

    public IReadOnlyList<UnitOfMeasureResult> Units { get; set; } = [];

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Size { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Color { get; set; }

    public IFormFile? ImageFile { get; set; }
}

public sealed class EditVariantViewModel
{
    public Guid ProductId { get; set; }

    public Guid VariantId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? SellingPrice { get; set; }

    [Range(0, 999999999999.99, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceNonNegative))]
    public decimal? DefaultPurchasePrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Barcode { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Size { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Color { get; set; }

    public string? CurrentImagePath { get; set; }

    public string? ProductImagePath { get; set; }

    public IFormFile? ImageFile { get; set; }

    public bool RemoveImage { get; set; }

    public bool IsActive { get; set; }
}

public sealed class CategoryListViewModel
{
    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_CategoryNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string NewCategoryName { get; set; } = string.Empty;

    public Guid? NewParentCategoryId { get; set; }

    public IReadOnlyList<CategoryHierarchyItem> BuildHierarchy()
    {
        var byParent = Categories.ToLookup(category => category.ParentCategoryId);
        var byId = Categories.Select(category => category.Id).ToHashSet();
        var visited = new HashSet<Guid>();
        var result = new List<CategoryHierarchyItem>();

        void Visit(CatalogCategoryResult node, int depth)
        {
            if (!visited.Add(node.Id))
            {
                return;
            }

            var children = byParent[node.Id].OrderBy(child => child.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            result.Add(new CategoryHierarchyItem(node, depth, children.Count));
            foreach (var child in children)
            {
                Visit(child, depth + 1);
            }
        }

        var roots = Categories
            .Where(category => !category.ParentCategoryId.HasValue || !byId.Contains(category.ParentCategoryId.Value))
            .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var root in roots)
        {
            Visit(root, 0);
        }

        foreach (var remaining in Categories.Where(category => !visited.Contains(category.Id)))
        {
            Visit(remaining, 0);
        }

        return result;
    }
}

public sealed record CategoryHierarchyItem(
    CatalogCategoryResult Category,
    int Depth,
    int ChildCount);

public sealed class EditCategoryViewModel
{
    public Guid CategoryId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_CategoryNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string Name { get; set; } = string.Empty;

    public string? ParentCategoryName { get; set; }
}

public sealed class BrandListViewModel
{
    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BrandNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string NewBrandName { get; set; } = string.Empty;
}

public sealed class EditBrandViewModel
{
    public Guid BrandId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BrandNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string Name { get; set; } = string.Empty;
}

public sealed class UnitOfMeasureListViewModel
{
    public IReadOnlyList<UnitOfMeasureResult> Units { get; set; } = [];
    public bool IncludeInactive { get; set; } = true;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_UnitNameRequired))]
    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string NewName { get; set; } = string.Empty;

    [StringLength(20, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength20))]
    public string? NewSymbol { get; set; }

    public bool NewAllowFractions { get; set; }
}

public sealed class EditUnitOfMeasureViewModel
{
    public Guid UnitOfMeasureId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_UnitNameRequired))]
    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string Name { get; set; } = string.Empty;

    [StringLength(20, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength20))]
    public string? Symbol { get; set; }

    public bool AllowFractions { get; set; }
}

public sealed class VariantUnitsViewModel
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public Guid ProductVariantId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public decimal BaseSellingPrice { get; set; }

    public IReadOnlyList<ProductVariantUnitResult> AssignedUnits { get; set; } = [];
    public IReadOnlyList<UnitOfMeasureResult> AvailableUnits { get; set; } = [];

    [Required]
    public Guid NewUnitOfMeasureId { get; set; }

    [Range(0.001, 999999999999.999)]
    public decimal NewConversionFactor { get; set; } = 1m;

    [Range(0, 999999999999.99)]
    public decimal NewSellingPrice { get; set; }

    [StringLength(200)]
    public string? NewBarcode { get; set; }

    public bool NewIsBaseUnit { get; set; }
    public bool NewIsDefaultSalesUnit { get; set; }
    public bool NewIsDefaultPurchaseUnit { get; set; }
}

public sealed class EditVariantUnitViewModel
{
    public Guid ProductId { get; set; }
    public Guid ProductVariantId { get; set; }
    public Guid VariantUnitId { get; set; }
    public decimal ConversionFactor { get; set; }
    public decimal SellingPrice { get; set; }
    public string? Barcode { get; set; }
    public bool IsDefaultSalesUnit { get; set; }
    public bool IsDefaultPurchaseUnit { get; set; }
}

public sealed class BarcodeLabelItemViewModel
{
    public Guid VariantId { get; set; }
    public Guid? VariantUnitId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string CodeToEncode { get; set; } = string.Empty;
    public bool UsesBarcode { get; set; }
    public string? Size { get; set; }
    public string? Color { get; set; }
    public string? UnitName { get; set; }
    public decimal SellingPrice { get; set; }
    public bool IsActive { get; set; }
    public int Copies { get; set; } = 1;
}

public sealed class PrintBarcodeLabelsViewModel
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public Guid? SelectedVariantId { get; set; }
    public Guid? SelectedVariantUnitId { get; set; }
    public string? StoreName { get; set; }
    public string LabelSize { get; set; } = "50x25";
    public bool ShowProductName { get; set; } = true;
    public bool ShowAttributes { get; set; } = true;
    public bool ShowPrice { get; set; } = true;
    public bool ShowSku { get; set; } = true;
    public List<BarcodeLabelItemViewModel> Items { get; set; } = [];
}

public sealed class ProductImportRowViewModel
{
    public int RowNumber { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string BaseUnit { get; set; } = string.Empty;
    public string SellingPrice { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string? Size { get; set; }
    public string? Color { get; set; }
    public bool Succeeded { get; set; }
    public Guid? CreatedProductId { get; set; }
    public string? GeneratedSku { get; set; }
    public bool AddedToExistingProduct { get; set; }
    public IReadOnlyList<string> FailureReasons { get; set; } = [];
}

public sealed class ProductImportReportViewModel
{
    public int TotalRows { get; set; }
    public int SucceededRows { get; set; }
    public int FailedRows { get; set; }
    public int CreatedProductsCount { get; set; }
    public int UpdatedProductsCount { get; set; }
    public IReadOnlyList<ProductImportRowViewModel> Rows { get; set; } = [];
}

public sealed class ImportProductsViewModel
{
    public IFormFile? ExcelFile { get; set; }
    public ProductImportReportViewModel? Report { get; set; }
}
