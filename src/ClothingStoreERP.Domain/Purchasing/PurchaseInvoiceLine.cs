using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.Domain.Purchasing;

public sealed class PurchaseInvoiceLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int RejectionReasonMaxLength = 500;
    public const int UnitNameSnapshotMaxLength = 100;

    private PurchaseInvoiceLine()
    {
        SkuSnapshot = null!;
    }

    private PurchaseInvoiceLine(
        Guid id,
        Guid purchaseInvoiceId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        decimal unitPurchasePrice,
        decimal lineTotal,
        string? rejectionReason,
        Guid? unitOfMeasureId,
        string? unitNameSnapshot,
        decimal conversionFactorSnapshot,
        decimal baseQuantity,
        decimal baseAcceptedQuantity)
    {
        Id = id;
        PurchaseInvoiceId = purchaseInvoiceId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        Quantity = quantity;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        UnitPurchasePrice = unitPurchasePrice;
        LineTotal = lineTotal;
        RejectionReason = rejectionReason;
        UnitOfMeasureId = unitOfMeasureId;
        UnitNameSnapshot = unitNameSnapshot;
        ConversionFactorSnapshot = conversionFactorSnapshot;
        BaseQuantity = baseQuantity;
        BaseAcceptedQuantity = baseAcceptedQuantity;
    }

    public Guid Id { get; private set; }

    public Guid PurchaseInvoiceId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal AcceptedQuantity { get; private set; }

    public decimal RejectedQuantity { get; private set; }

    public Guid? UnitOfMeasureId { get; private set; }

    public string? UnitNameSnapshot { get; private set; }

    public decimal ConversionFactorSnapshot { get; private set; } = 1m;

    public decimal BaseQuantity { get; private set; }

    public decimal BaseAcceptedQuantity { get; private set; }

    public decimal UnitPurchasePrice { get; private set; }

    public decimal LineTotal { get; private set; }

    public string? RejectionReason { get; private set; }

    public static PurchaseInvoiceLine Create(
        Guid purchaseInvoiceId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        decimal unitPurchasePrice,
        string? rejectionReason = null,
        Guid? unitOfMeasureId = null,
        string? unitNameSnapshot = null,
        decimal conversionFactorSnapshot = 1m)
    {
        if (purchaseInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(purchaseInvoiceId));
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
        QuantityValidation.EnsureNonNegative(acceptedQuantity, nameof(acceptedQuantity));
        QuantityValidation.EnsureNonNegative(rejectedQuantity, nameof(rejectedQuantity));

        if (acceptedQuantity + rejectedQuantity != quantity)
        {
            throw new ArgumentException("Accepted quantity plus rejected quantity must equal total quantity.", nameof(quantity));
        }

        string? normalizedReason = null;
        if (rejectedQuantity > 0m)
        {
            if (string.IsNullOrWhiteSpace(rejectionReason))
            {
                throw new ArgumentException("Rejection reason is required when rejected quantity is greater than zero.", nameof(rejectionReason));
            }

            normalizedReason = rejectionReason.Trim();
            if (normalizedReason.Length > RejectionReasonMaxLength)
            {
                throw new ArgumentException($"Rejection reason cannot exceed {RejectionReasonMaxLength} characters.", nameof(rejectionReason));
            }
        }
        else if (!string.IsNullOrWhiteSpace(rejectionReason))
        {
            normalizedReason = rejectionReason.Trim();
            if (normalizedReason.Length > RejectionReasonMaxLength)
            {
                throw new ArgumentException($"Rejection reason cannot exceed {RejectionReasonMaxLength} characters.", nameof(rejectionReason));
            }
        }

        MoneyValidation.EnsureNonNegative(unitPurchasePrice, nameof(unitPurchasePrice));

        // Approved OQ-03: rejected quantities do not contribute to payable amount.
        var lineTotal = MoneyValidation.Round2(acceptedQuantity * unitPurchasePrice);
        if (lineTotal > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(unitPurchasePrice), "Line total exceeds the maximum supported decimal(18,2) value.");
        }

        var baseQuantity = QuantityValidation.ComputeBaseQuantity(quantity, conversionFactorSnapshot, nameof(quantity));
        var baseAcceptedQuantity = QuantityValidation.ComputeBaseQuantity(acceptedQuantity, conversionFactorSnapshot, nameof(acceptedQuantity));
        string? normalizedUnitName = null;
        if (!string.IsNullOrWhiteSpace(unitNameSnapshot))
        {
            normalizedUnitName = unitNameSnapshot.Trim();
            if (normalizedUnitName.Length > UnitNameSnapshotMaxLength)
            {
                throw new ArgumentException($"Unit name snapshot cannot exceed {UnitNameSnapshotMaxLength} characters.", nameof(unitNameSnapshot));
            }
        }

        return new PurchaseInvoiceLine(
            Guid.NewGuid(),
            purchaseInvoiceId,
            productId,
            productVariantId,
            trimmedSku,
            quantity,
            acceptedQuantity,
            rejectedQuantity,
            unitPurchasePrice,
            lineTotal,
            normalizedReason,
            unitOfMeasureId,
            normalizedUnitName,
            conversionFactorSnapshot,
            baseQuantity,
            baseAcceptedQuantity);
    }
}
