using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

public sealed class CatalogSearchViewModel
{
    public string? Name { get; set; }

    public string? Description { get; set; }

    public string? Size { get; set; }

    public string? Color { get; set; }

    public string? Sku { get; set; }

    public string? Barcode { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? BrandId { get; set; }

    public bool IncludeInactive { get; set; }

    public IReadOnlyList<CatalogProductResult> Results { get; set; } = [];

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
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

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? InitialSku { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    public decimal? InitialSellingPrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? InitialBarcode { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? InitialSize { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? InitialColor { get; set; }

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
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

    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
}

public sealed class AddVariantViewModel
{
    public Guid ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Sku { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    public decimal? SellingPrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Barcode { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Size { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Color { get; set; }
}

public sealed class EditVariantViewModel
{
    public Guid ProductId { get; set; }

    public Guid VariantId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_SkuRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_PriceRequired))]
    public decimal? SellingPrice { get; set; }

    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string? Barcode { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Size { get; set; }

    [StringLength(100, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength100))]
    public string? Color { get; set; }

    public bool IsActive { get; set; }
}

public sealed class CategoryListViewModel
{
    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_CategoryNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string NewCategoryName { get; set; } = string.Empty;

    public Guid? NewParentCategoryId { get; set; }
}

public sealed class BrandListViewModel
{
    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_BrandNameRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Catalog_MaxLength200))]
    public string NewBrandName { get; set; } = string.Empty;
}
