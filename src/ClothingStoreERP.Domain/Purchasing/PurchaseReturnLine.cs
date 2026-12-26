using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.Domain.Purchasing;

public sealed class PurchaseReturnLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int NotesMaxLength = 1000;
    public const int UnitNameSnapshotMaxLength = 100;

    private PurchaseReturnLine()
    {
        SkuSnapshot = null!;
    }

    private PurchaseReturnLine(
        Guid id,
        Guid purchaseReturnId,
        Guid purchaseInvoiceLineId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal returnQuantity,
        decimal unitPurchasePrice,
        decimal grossReturnAmount,
        decimal proratedDiscountAmount,
        decimal returnAmount,
        string? notes,
        Guid? unitOfMeasureId,
        string? unitNameSnapshot,
        decimal conversionFactorSnapshot,
        decimal baseQuantity)
    {
        Id = id;
        PurchaseReturnId = purchaseReturnId;
        PurchaseInvoiceLineId = purchaseInvoiceLineId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        ReturnQuantity = returnQuantity;
        UnitPurchasePrice = unitPurchasePrice;
        GrossReturnAmount = grossReturnAmount;
        ProratedDiscountAmount = proratedDiscountAmount;
        ReturnAmount = returnAmount;
        Notes = notes;
        UnitOfMeasureId = unitOfMeasureId;
        UnitNameSnapshot = unitNameSnapshot;
        ConversionFactorSnapshot = conversionFactorSnapshot;
        BaseQuantity = baseQuantity;
    }

    public Guid Id { get; private set; }

    public Guid PurchaseReturnId { get; private set; }

    public Guid PurchaseInvoiceLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public decimal ReturnQuantity { get; private set; }

    public Guid? UnitOfMeasureId { get; private set; }

    public string? UnitNameSnapshot { get; private set; }

    public decimal ConversionFactorSnapshot { get; private set; } = 1m;

    public decimal BaseQuantity { get; private set; }

    public decimal UnitPurchasePrice { get; private set; }

    /// <summary>
    /// Gross return value before invoice-level discount proration (Round2(ReturnQuantity * UnitPurchasePrice)).
    /// </summary>
    public decimal GrossReturnAmount { get; private set; }

    /// <summary>
    /// Prorated share of the original invoice-level discount reversed by this return line (ACC-OQ-07).
    /// </summary>
    public decimal ProratedDiscountAmount { get; private set; }

    /// <summary>
    /// Net discounted return amount (GrossReturnAmount - ProratedDiscountAmount) (ACC-OQ-07, ACC-OQ-09).
    /// </summary>
    public decimal ReturnAmount { get; private set; }

    public string? Notes { get; private set; }

    public static PurchaseReturnLine Create(
        Guid purchaseReturnId,
        Guid purchaseInvoiceLineId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal returnQuantity,
        decimal originalInvoiceLineUnitPurchasePrice,
        string? notes = null)
    {
        return CreateWithDiscount(
            purchaseReturnId,
            purchaseInvoiceLineId,
            productId,
            productVariantId,
            skuSnapshot,
            returnQuantity,
            originalInvoiceLineUnitPurchasePrice,
            proratedDiscountAmount: 0m,
            notes);
    }

    public static PurchaseReturnLine CreateWithDiscount(
        Guid purchaseReturnId,
        Guid purchaseInvoiceLineId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal returnQuantity,
        decimal originalInvoiceLineUnitPurchasePrice,
        decimal proratedDiscountAmount,
        string? notes = null,
        Guid? unitOfMeasureId = null,
        string? unitNameSnapshot = null,
        decimal conversionFactorSnapshot = 1m)
    {
        if (purchaseReturnId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Return ID cannot be empty.", nameof(purchaseReturnId));
        }

        if (purchaseInvoiceLineId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice Line ID cannot be empty.", nameof(purchaseInvoiceLineId));
        }

        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Product ID cannot be empty.", nameof(productId));
        }

        if (productVariantId == Guid.Empty)
        {
            throw new ArgumentException("Product Variant ID cannot be empty.", nameof(productVariantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(skuSnapshot);
        var trimmedSku = skuSnapshot.Trim();
        if (trimmedSku.Length > SkuSnapshotMaxLength)
        {
            throw new ArgumentException($"SKU snapshot cannot exceed {SkuSnapshotMaxLength} characters.", nameof(skuSnapshot));
        }

        QuantityValidation.EnsurePositive(returnQuantity, nameof(returnQuantity));
        MoneyValidation.EnsureNonNegative(originalInvoiceLineUnitPurchasePrice, nameof(originalInvoiceLineUnitPurchasePrice));
        MoneyValidation.EnsureNonNegative(proratedDiscountAmount, nameof(proratedDiscountAmount));

        var grossReturnAmount = MoneyValidation.Round2(returnQuantity * originalInvoiceLineUnitPurchasePrice);
        if (grossReturnAmount > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(originalInvoiceLineUnitPurchasePrice),
                "Gross return amount exceeds the maximum supported decimal(18,2) value.");
        }

        if (proratedDiscountAmount > grossReturnAmount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(proratedDiscountAmount),
                "Prorated discount amount cannot exceed gross return amount.");
        }

        var returnAmount = MoneyValidation.Round2(grossReturnAmount - proratedDiscountAmount);

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        var baseQuantity = QuantityValidation.ComputeBaseQuantity(returnQuantity, conversionFactorSnapshot, nameof(returnQuantity));
        string? normalizedUnitName = null;
        if (!string.IsNullOrWhiteSpace(unitNameSnapshot))
        {
            normalizedUnitName = unitNameSnapshot.Trim();
            if (normalizedUnitName.Length > UnitNameSnapshotMaxLength)
            {
                throw new ArgumentException($"Unit name snapshot cannot exceed {UnitNameSnapshotMaxLength} characters.", nameof(unitNameSnapshot));
            }
        }

        return new PurchaseReturnLine(
            Guid.NewGuid(),
            purchaseReturnId,
            purchaseInvoiceLineId,
            productId,
            productVariantId,
            trimmedSku,
            returnQuantity,
            originalInvoiceLineUnitPurchasePrice,
            grossReturnAmount,
            proratedDiscountAmount,
            returnAmount,
            normalizedNotes,
            unitOfMeasureId,
            normalizedUnitName,
            conversionFactorSnapshot,
            baseQuantity);
    }

    internal void ApplyDiscountProration(decimal proratedDiscountAmount)
    {
        MoneyValidation.EnsureNonNegative(proratedDiscountAmount, nameof(proratedDiscountAmount));
        if (proratedDiscountAmount > GrossReturnAmount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(proratedDiscountAmount),
                "Prorated discount amount cannot exceed gross return amount.");
        }

        ProratedDiscountAmount = proratedDiscountAmount;
        ReturnAmount = MoneyValidation.Round2(GrossReturnAmount - proratedDiscountAmount);
    }
}
