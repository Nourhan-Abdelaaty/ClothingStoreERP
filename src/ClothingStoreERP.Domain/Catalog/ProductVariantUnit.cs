using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Catalog;

public sealed class ProductVariantUnit
{
    public const int BarcodeMaxLength = 200;

    private ProductVariantUnit()
    {
    }

    private ProductVariantUnit(
        Guid id,
        Guid productVariantId,
        Guid unitOfMeasureId,
        decimal conversionFactor,
        decimal sellingPrice,
        string? barcode,
        bool isBaseUnit,
        bool isDefaultSalesUnit,
        bool isDefaultPurchaseUnit,
        bool isActive)
    {
        Id = id;
        ProductVariantId = productVariantId;
        UnitOfMeasureId = unitOfMeasureId;
        ConversionFactor = conversionFactor;
        SellingPrice = sellingPrice;
        Barcode = barcode;
        IsBaseUnit = isBaseUnit;
        IsDefaultSalesUnit = isDefaultSalesUnit;
        IsDefaultPurchaseUnit = isDefaultPurchaseUnit;
        IsActive = isActive;
    }

    public Guid Id { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public Guid UnitOfMeasureId { get; private set; }

    public decimal ConversionFactor { get; private set; }

    public decimal SellingPrice { get; private set; }

    public string? Barcode { get; private set; }

    public bool IsBaseUnit { get; private set; }

    public bool IsDefaultSalesUnit { get; private set; }

    public bool IsDefaultPurchaseUnit { get; private set; }

    public bool IsActive { get; private set; }

    public static ProductVariantUnit Create(
        Guid productVariantId,
        Guid unitOfMeasureId,
        decimal conversionFactor,
        decimal sellingPrice,
        string? barcode = null,
        bool isBaseUnit = false,
        bool isDefaultSalesUnit = false,
        bool isDefaultPurchaseUnit = false)
    {
        if (productVariantId == Guid.Empty)
        {
            throw new ArgumentException("Product Variant ID cannot be empty.", nameof(productVariantId));
        }

        if (unitOfMeasureId == Guid.Empty)
        {
            throw new ArgumentException("Unit of Measure ID cannot be empty.", nameof(unitOfMeasureId));
        }

        ValidateConversionFactor(conversionFactor, isBaseUnit);
        MoneyValidation.EnsureNonNegative(sellingPrice, nameof(sellingPrice));
        var normalizedBarcode = NormalizeOptionalBarcode(barcode);

        return new ProductVariantUnit(
            Guid.NewGuid(),
            productVariantId,
            unitOfMeasureId,
            conversionFactor,
            sellingPrice,
            normalizedBarcode,
            isBaseUnit,
            isDefaultSalesUnit,
            isDefaultPurchaseUnit,
            isActive: true);
    }

    public void Update(
        decimal conversionFactor,
        decimal sellingPrice,
        string? barcode,
        bool isDefaultSalesUnit,
        bool isDefaultPurchaseUnit)
    {
        ValidateConversionFactor(conversionFactor, IsBaseUnit);
        MoneyValidation.EnsureNonNegative(sellingPrice, nameof(sellingPrice));
        ConversionFactor = conversionFactor;
        SellingPrice = sellingPrice;
        Barcode = NormalizeOptionalBarcode(barcode);
        IsDefaultSalesUnit = isDefaultSalesUnit;
        IsDefaultPurchaseUnit = isDefaultPurchaseUnit;
    }

    public void ChangeSellingPrice(decimal sellingPrice)
    {
        MoneyValidation.EnsureNonNegative(sellingPrice, nameof(sellingPrice));
        SellingPrice = sellingPrice;
    }

    public void SetDefaults(bool isDefaultSalesUnit, bool isDefaultPurchaseUnit)
    {
        IsDefaultSalesUnit = isDefaultSalesUnit;
        IsDefaultPurchaseUnit = isDefaultPurchaseUnit;
    }

    public void Activate()
    {
        IsActive = true;
    }

    public void Deactivate()
    {
        if (IsBaseUnit)
        {
            throw new InvalidOperationException("The base unit of a Product Variant cannot be deactivated.");
        }

        IsActive = false;
        IsDefaultSalesUnit = false;
        IsDefaultPurchaseUnit = false;
    }

    private static void ValidateConversionFactor(decimal conversionFactor, bool isBaseUnit)
    {
        QuantityValidation.EnsurePositive(conversionFactor, nameof(conversionFactor));
        if (isBaseUnit && conversionFactor != 1m)
        {
            throw new ArgumentException("The base unit conversion factor must be exactly 1.", nameof(conversionFactor));
        }
    }

    private static string? NormalizeOptionalBarcode(string? barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode))
        {
            return null;
        }

        var trimmed = barcode.Trim();
        if (trimmed.Length > BarcodeMaxLength)
        {
            throw new ArgumentException($"Barcode cannot exceed {BarcodeMaxLength} characters.", nameof(barcode));
        }

        return trimmed;
    }
}
