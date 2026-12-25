using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class SalesReturnLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int NotesMaxLength = 1000;
    public const int UnitNameSnapshotMaxLength = 100;

    private SalesReturnLine()
    {
        SkuSnapshot = null!;
    }

    private SalesReturnLine(
        Guid id,
        Guid salesReturnId,
        Guid salesInvoiceLineId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal unitRefundAmount,
        decimal returnAmount,
        string? notes,
        Guid? unitOfMeasureId,
        string? unitNameSnapshot,
        decimal conversionFactorSnapshot,
        decimal baseQuantity)
    {
        Id = id;
        SalesReturnId = salesReturnId;
        SalesInvoiceLineId = salesInvoiceLineId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        Quantity = quantity;
        UnitRefundAmount = unitRefundAmount;
        ReturnAmount = returnAmount;
        Notes = notes;
        UnitOfMeasureId = unitOfMeasureId;
        UnitNameSnapshot = unitNameSnapshot;
        ConversionFactorSnapshot = conversionFactorSnapshot;
        BaseQuantity = baseQuantity;
    }

    public Guid Id { get; private set; }

    public Guid SalesReturnId { get; private set; }

    public Guid SalesInvoiceLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public decimal Quantity { get; private set; }

    public Guid? UnitOfMeasureId { get; private set; }

    public string? UnitNameSnapshot { get; private set; }

    public decimal ConversionFactorSnapshot { get; private set; } = 1m;

    public decimal BaseQuantity { get; private set; }

    /// <summary>
    /// Effective net discounted unit refund value after line-level and proportional invoice-level discounts (UD-04).
    /// </summary>
    public decimal UnitRefundAmount { get; private set; }

    /// <summary>
    /// Actual net discounted return amount for this line (UD-04). Never derived from undiscounted gross price.
    /// </summary>
    public decimal ReturnAmount { get; private set; }

    /// <summary>
    /// Reversed MWAC Cost of Goods Sold captured from the original SalesInvoiceLine (Phase 7).
    /// Null only for historical pre-Phase-7 rows.
    /// </summary>
    public decimal? ReversedCogsAmount { get; private set; }

    public void RecordReversedCogsAmount(decimal reversedCogsAmount)
    {
        MoneyValidation.EnsureNonNegative(reversedCogsAmount, nameof(reversedCogsAmount));
        if (ReversedCogsAmount.HasValue)
        {
            throw new InvalidOperationException("Reversed COGS amount has already been recorded for this sales return line.");
        }

        ReversedCogsAmount = MoneyValidation.Round2(reversedCogsAmount);
    }

    public string? Notes { get; private set; }

    public static SalesReturnLine Create(
        Guid salesReturnId,
        Guid salesInvoiceLineId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal netDiscountedReturnAmount,
        string? notes = null,
        Guid? unitOfMeasureId = null,
        string? unitNameSnapshot = null,
        decimal conversionFactorSnapshot = 1m)
    {
        if (salesReturnId == Guid.Empty)
        {
            throw new ArgumentException("Sales Return ID cannot be empty.", nameof(salesReturnId));
        }

        if (salesInvoiceLineId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice Line ID cannot be empty.", nameof(salesInvoiceLineId));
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

        QuantityValidation.EnsurePositive(quantity, nameof(quantity));
        MoneyValidation.EnsureNonNegative(netDiscountedReturnAmount, nameof(netDiscountedReturnAmount));

        var unitRefundAmount = MoneyValidation.Round2(netDiscountedReturnAmount / quantity);

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        var baseQuantity = QuantityValidation.ComputeBaseQuantity(quantity, conversionFactorSnapshot, nameof(quantity));
        string? normalizedUnitName = null;
        if (!string.IsNullOrWhiteSpace(unitNameSnapshot))
        {
            normalizedUnitName = unitNameSnapshot.Trim();
            if (normalizedUnitName.Length > UnitNameSnapshotMaxLength)
            {
                throw new ArgumentException($"Unit name snapshot cannot exceed {UnitNameSnapshotMaxLength} characters.", nameof(unitNameSnapshot));
            }
        }

        return new SalesReturnLine(
            Guid.NewGuid(),
            salesReturnId,
            salesInvoiceLineId,
            productId,
            productVariantId,
            trimmedSku,
            quantity,
            unitRefundAmount,
            netDiscountedReturnAmount,
            normalizedNotes,
            unitOfMeasureId,
            normalizedUnitName,
            conversionFactorSnapshot,
            baseQuantity);
    }
}
