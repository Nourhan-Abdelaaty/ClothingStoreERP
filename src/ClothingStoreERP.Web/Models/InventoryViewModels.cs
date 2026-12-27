using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

public sealed class MaxDecimalScaleAttribute : ValidationAttribute
{
    private readonly int _maxScale;

    public MaxDecimalScaleAttribute(int maxScale)
    {
        _maxScale = maxScale;
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not decimal decimalValue)
        {
            return true;
        }

        return GetScale(decimalValue) <= _maxScale;
    }

    private static int GetScale(decimal value)
    {
        var bits = decimal.GetBits(value);
        return (bits[3] >> 16) & 0xFF;
    }
}

public sealed class PositiveDecimalAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        return value is decimal decimalValue && decimalValue > 0m;
    }
}

public sealed class NonNegativeDecimalAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        return value is decimal decimalValue && decimalValue >= 0m;
    }
}

public sealed class StockBalanceSearchViewModel
{
    public string? Name { get; set; }
    public string? Size { get; set; }
    public string? Color { get; set; }
    public string? Sku { get; set; }
    public string? Barcode { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? BrandId { get; set; }
    public Guid? WarehouseId { get; set; }
    public StockFilterState StockState { get; set; } = StockFilterState.All;
    public bool IncludeInactive { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = InventoryDefaults.DefaultPageSize;

    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];
    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
    public PagedResult<VariantStockResult> Results { get; set; } =
        new([], 1, InventoryDefaults.DefaultPageSize, 0);

    public int TotalPages => Results.PageSize <= 0
        ? 0
        : (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize);

    public bool HasAnyFilter =>
        !string.IsNullOrWhiteSpace(Name)
        || !string.IsNullOrWhiteSpace(Size)
        || !string.IsNullOrWhiteSpace(Color)
        || !string.IsNullOrWhiteSpace(Sku)
        || !string.IsNullOrWhiteSpace(Barcode)
        || CategoryId.HasValue
        || BrandId.HasValue
        || WarehouseId.HasValue
        || StockState != StockFilterState.All
        || IncludeInactive;
}

public sealed class ProductStockViewModel
{
    public bool DefaultWarehouseMissing { get; set; }
    public ProductStockResult? Product { get; set; }
}

public sealed class StockMovementSearchViewModel
{
    public Guid? ProductId { get; set; }
    public Guid? ProductVariantId { get; set; }
    public string? Sku { get; set; }
    public string? Barcode { get; set; }
    public StockMovementType? MovementType { get; set; }
    public StockMovementDirection? Direction { get; set; }
    public StockMovementSource? SourceType { get; set; }
    public Guid? OpeningBalanceBatchId { get; set; }
    public Guid? StocktakeSessionId { get; set; }
    public Guid? StockTransferId { get; set; }
    public Guid? WarehouseId { get; set; }
    public DateTimeOffset? FromUtc { get; set; }
    public DateTimeOffset? ToUtc { get; set; }
    public string? PerformedByUserId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = InventoryDefaults.DefaultPageSize;

    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public PagedResult<StockMovementResult> Results { get; set; } =
        new([], 1, InventoryDefaults.DefaultPageSize, 0);

    public int TotalPages => Results.PageSize <= 0
        ? 0
        : (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize);
}

public sealed class ManualAdjustmentViewModel : IValidatableObject
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_VariantRequired))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Catalog_Sku))]
    public Guid? ProductVariantId { get; set; }

    public Guid? ProductId { get; set; }

    public Guid? WarehouseId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_VariantRequired))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Direction))]
    public StockMovementDirection Direction { get; set; } = StockMovementDirection.Increase;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityPositive))]
    [PositiveDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityPositive))]
    [MaxDecimalScale(3, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityScale))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Quantity))]
    public decimal? Quantity { get; set; }

    [NonNegativeDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    [MaxDecimalScale(2, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_TotalValue))]
    public decimal? TotalValue { get; set; }

    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_AdjustmentCategory))]
    public AdjustmentCategory AdjustmentCategory { get; set; } = AdjustmentCategory.Shortage;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_ReasonRequired))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_ReasonMaxLength))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Reason))]
    public string Reason { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_NotesMaxLength))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Notes))]
    public string? Notes { get; set; }

    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public VariantStockResult? SelectedVariant { get; set; }
    public IReadOnlyList<VariantStockResult> AvailableVariants { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Direction == StockMovementDirection.Increase)
        {
            if (!TotalValue.HasValue)
            {
                yield return new ValidationResult(
                    nameof(SharedResource.Inventory_Error_CostBasisRequired),
                    [nameof(TotalValue)]);
            }
            else if (TotalValue.Value > MoneyValidation.MaxValue)
            {
                yield return new ValidationResult(
                    nameof(SharedResource.Inventory_Error_InvalidTotalValue),
                    [nameof(TotalValue)]);
            }
        }
        else if (Direction == StockMovementDirection.Decrease && !Enum.IsDefined(AdjustmentCategory))
        {
            yield return new ValidationResult(
                nameof(SharedResource.Inventory_Error_InvalidAdjustmentCategory),
                [nameof(AdjustmentCategory)]);
        }
    }
}

public sealed class OpeningBalanceBatchListViewModel
{
    public Guid? WarehouseId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = InventoryDefaults.DefaultPageSize;
    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public PagedResult<OpeningBalanceBatchSummaryResult> Results { get; set; } =
        new([], 1, InventoryDefaults.DefaultPageSize, 0);

    public int TotalPages => Results.PageSize <= 0
        ? 0
        : (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize);
}

public sealed class OpeningBalanceLineViewModel
{
    public Guid? ProductVariantId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? UnitOfMeasureId { get; set; }

    [PositiveDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityPositive))]
    [MaxDecimalScale(3, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityScale))]
    public decimal? Quantity { get; set; }

    [NonNegativeDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidUnitCost))]
    [MaxDecimalScale(2, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidUnitCost))]
    public decimal? UnitCost { get; set; }

    [NonNegativeDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    [MaxDecimalScale(2, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    public decimal? TotalValue { get; set; }
}

public sealed class CreateOpeningBalanceViewModel : IValidatableObject
{
    public Guid? WarehouseId { get; set; }

    [StringLength(1000, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_NotesMaxLength))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Notes))]
    public string? Notes { get; set; }

    public List<OpeningBalanceLineViewModel> Lines { get; set; } = [new()];

    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<VariantStockResult> ActiveVariants { get; set; } = [];
    public Dictionary<Guid, IReadOnlyList<ClothingStoreERP.Application.Catalog.ProductVariantUnitResult>> VariantUnitsByVariantId { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var populatedLines = Lines
            .Where(line => line is not null && (line.ProductVariantId.HasValue || line.Quantity.HasValue || line.UnitCost.HasValue || line.TotalValue.HasValue))
            .ToList();

        if (populatedLines.Count == 0)
        {
            yield return new ValidationResult(
                SharedResource.Inventory_Error_AtLeastOneLine,
                [nameof(Lines)]);
            yield break;
        }

        var seenVariants = new HashSet<Guid>();
        for (var i = 0; i < Lines.Count; i++)
        {
            var line = Lines[i];
            if (line is null || (!line.ProductVariantId.HasValue && !line.Quantity.HasValue && !line.UnitCost.HasValue && !line.TotalValue.HasValue))
            {
                continue;
            }

            if (!line.ProductVariantId.HasValue || line.ProductVariantId.Value == Guid.Empty)
            {
                yield return new ValidationResult(
                    SharedResource.Inventory_Error_VariantRequired,
                    [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.ProductVariantId)}"]);
            }
            else if (!seenVariants.Add(line.ProductVariantId.Value))
            {
                yield return new ValidationResult(
                    SharedResource.Inventory_Error_DuplicateVariantLine,
                    [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.ProductVariantId)}"]);
            }

            if (!line.Quantity.HasValue || line.Quantity.Value <= 0m)
            {
                yield return new ValidationResult(
                    SharedResource.Inventory_Error_QuantityPositive,
                    [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.Quantity)}"]);
            }

            if (line.UnitCost.HasValue)
            {
                if (line.UnitCost.Value < 0m
                    || line.UnitCost.Value > MoneyValidation.MaxValue
                    || !MoneyValidation.HasValidScale(line.UnitCost.Value))
                {
                    yield return new ValidationResult(
                        SharedResource.Inventory_Error_InvalidUnitCost,
                        [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.UnitCost)}"]);
                }
                else if (line.Quantity.HasValue && line.Quantity.Value > 0m)
                {
                    var computedTotal = MoneyValidation.Round2(line.Quantity.Value * line.UnitCost.Value);
                    if (computedTotal > MoneyValidation.MaxValue)
                    {
                        yield return new ValidationResult(
                            SharedResource.Inventory_Error_InvalidTotalValue,
                            [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.TotalValue)}"]);
                    }
                }
            }
            else if (!line.TotalValue.HasValue)
            {
                yield return new ValidationResult(
                    SharedResource.Inventory_Error_CostBasisRequired,
                    [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.TotalValue)}"]);
            }
            else if (line.TotalValue.Value < 0m
                || line.TotalValue.Value > MoneyValidation.MaxValue
                || !MoneyValidation.HasValidScale(line.TotalValue.Value))
            {
                yield return new ValidationResult(
                    SharedResource.Inventory_Error_InvalidTotalValue,
                    [$"{nameof(Lines)}[{i}].{nameof(OpeningBalanceLineViewModel.TotalValue)}"]);
            }
        }
    }
}

public sealed class OpeningBalanceDetailsViewModel
{
    public bool DefaultWarehouseMissing { get; set; }
    public OpeningBalanceBatchDetailResult? Batch { get; set; }
}

public sealed class StocktakeListViewModel
{
    public StocktakeStatus? Status { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = InventoryDefaults.DefaultPageSize;
    public bool DefaultWarehouseMissing { get; set; }
    public PagedResult<StocktakeSessionSummaryResult> Results { get; set; } =
        new([], 1, InventoryDefaults.DefaultPageSize, 0);

    public int TotalPages => Results.PageSize <= 0
        ? 0
        : (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize);
}

public sealed class CreateStocktakeViewModel : IValidatableObject
{
    public Guid? WarehouseId { get; set; }

    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_StocktakeScope))]
    public StocktakeScopeType ScopeType { get; set; } = StocktakeScopeType.AllActive;

    public List<Guid> ProductIds { get; set; } = [];
    public List<Guid> CategoryIds { get; set; } = [];
    public List<Guid> BrandIds { get; set; } = [];
    public List<Guid> ProductVariantIds { get; set; } = [];

    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_SkuIdsLabel))]
    public string? ExplicitVariantIdsText { get; set; }

    [StringLength(1000, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_NotesMaxLength))]
    [Display(ResourceType = typeof(SharedResource), Name = nameof(SharedResource.Inventory_Notes))]
    public string? Notes { get; set; }

    public bool DefaultWarehouseMissing { get; set; }
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<CatalogProductResult> Products { get; set; } = [];
    public IReadOnlyList<CatalogCategoryResult> Categories { get; set; } = [];
    public IReadOnlyList<CatalogBrandResult> Brands { get; set; } = [];
    public IReadOnlyList<VariantStockResult> Variants { get; set; } = [];

    public IReadOnlyList<Guid> GetCombinedVariantIds()
    {
        var ids = new HashSet<Guid>(ProductVariantIds.Where(id => id != Guid.Empty));
        if (!string.IsNullOrWhiteSpace(ExplicitVariantIdsText))
        {
            var tokens = ExplicitVariantIdsText.Split(
                [',', ';', '\r', '\n', ' ', '\t'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var token in tokens)
            {
                if (Guid.TryParse(token, out var parsed) && parsed != Guid.Empty)
                {
                    ids.Add(parsed);
                }
            }
        }

        return ids.ToList();
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ScopeType == StocktakeScopeType.Subset)
        {
            var hasProducts = ProductIds.Any(id => id != Guid.Empty);
            var hasCategories = CategoryIds.Any(id => id != Guid.Empty);
            var hasBrands = BrandIds.Any(id => id != Guid.Empty);
            var hasVariants = GetCombinedVariantIds().Count > 0;

            if (!hasProducts && !hasCategories && !hasBrands && !hasVariants)
            {
                yield return new ValidationResult(
                    nameof(SharedResource.Inventory_Error_SubsetSelectionRequired),
                    [nameof(ScopeType)]);
            }
        }
    }
}

public sealed class StocktakeCountLineViewModel : IValidatableObject
{
    public Guid ProductVariantId { get; set; }

    [NonNegativeDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_PhysicalQuantityNonNegative))]
    [MaxDecimalScale(3, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityScale))]
    public decimal? PhysicalQuantity { get; set; }

    [NonNegativeDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    [MaxDecimalScale(2, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_InvalidTotalValue))]
    public decimal? TotalValue { get; set; }

    [StringLength(500, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_LineNotesMaxLength))]
    public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TotalValue.HasValue && TotalValue.Value > MoneyValidation.MaxValue)
        {
            yield return new ValidationResult(
                nameof(SharedResource.Inventory_Error_InvalidTotalValue),
                [nameof(TotalValue)]);
        }
    }
}

public sealed class SaveStocktakeCountsViewModel
{
    public Guid SessionId { get; set; }
    public List<StocktakeCountLineViewModel> Lines { get; set; } = [];
}

public sealed class StocktakeDetailsViewModel
{
    public bool DefaultWarehouseMissing { get; set; }
    public StocktakeSessionDetailResult? Session { get; set; }
    public IReadOnlyList<StocktakeDriftItem> DriftItems { get; set; } = [];
}

public sealed class WarehouseListViewModel
{
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
}

public sealed class CreateWarehouseViewModel
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    [StringLength(50, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_StringLength))]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_StringLength))]
    public string Name { get; set; } = string.Empty;

    [StringLength(450)]
    public string? ResponsibleUserId { get; set; }

    public IReadOnlyList<WarehouseUserOptionResult> UserOptions { get; set; } = [];
}

public sealed class EditWarehouseViewModel
{
    public Guid Id { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    [StringLength(50, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_StringLength))]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    [StringLength(200, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_StringLength))]
    public string Name { get; set; } = string.Empty;

    [StringLength(450)]
    public string? ResponsibleUserId { get; set; }

    public bool IsDefault { get; set; }
    public bool IsActive { get; set; }
    public IReadOnlyList<WarehouseUserOptionResult> UserOptions { get; set; } = [];
}

public sealed class StockTransferListViewModel
{
    public StockTransferStatus? Status { get; set; }
    public Guid? WarehouseId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = InventoryDefaults.DefaultPageSize;
    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public PagedResult<StockTransferSummaryResult> Results { get; set; } =
        new([], 1, InventoryDefaults.DefaultPageSize, 0);

    public int TotalPages => Results.PageSize <= 0
        ? 0
        : (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize);
}

public sealed class StockTransferLineViewModel
{
    public Guid? ProductVariantId { get; set; }

    [PositiveDecimal(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityPositive))]
    [MaxDecimalScale(3, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Inventory_Error_QuantityScale))]
    public decimal? Quantity { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

public sealed class CreateStockTransferViewModel : IValidatableObject
{
    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    public Guid? FromWarehouseId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Validation_Required))]
    public Guid? ToWarehouseId { get; set; }

    public DateOnly TransferDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [StringLength(1000)]
    public string? Notes { get; set; }

    public bool PostImmediately { get; set; } = true;

    public List<StockTransferLineViewModel> Lines { get; set; } = [new()];

    public IReadOnlyList<WarehouseSummaryResult> Warehouses { get; set; } = [];
    public IReadOnlyList<VariantStockResult> ActiveVariants { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromWarehouseId.HasValue && ToWarehouseId.HasValue && FromWarehouseId.Value == ToWarehouseId.Value)
        {
            yield return new ValidationResult(
                "Inventory_Error_SameSourceAndDestinationWarehouse",
                [nameof(ToWarehouseId)]);
        }

        var populated = Lines
            .Where(l => l is not null && (l.ProductVariantId.HasValue || l.Quantity.HasValue))
            .ToList();
        if (populated.Count == 0)
        {
            yield return new ValidationResult(
                SharedResource.Inventory_Error_AtLeastOneLine,
                [nameof(Lines)]);
        }
    }
}

public sealed class StockTransferDetailsViewModel
{
    public StockTransferDetailResult? Transfer { get; set; }
}
