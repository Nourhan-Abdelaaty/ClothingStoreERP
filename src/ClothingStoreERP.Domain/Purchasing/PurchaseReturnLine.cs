using ClothingStoreERP.Domain.Inventory;

namespace ClothingStoreERP.Domain.Purchasing;

public sealed class PurchaseReturnLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int NotesMaxLength = 1000;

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
        decimal returnAmount,
        string? notes)
    {
        Id = id;
        PurchaseReturnId = purchaseReturnId;
        PurchaseInvoiceLineId = purchaseInvoiceLineId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        ReturnQuantity = returnQuantity;
        UnitPurchasePrice = unitPurchasePrice;
        ReturnAmount = returnAmount;
        Notes = notes;
    }

    public Guid Id { get; private set; }

    public Guid PurchaseReturnId { get; private set; }

    public Guid PurchaseInvoiceLineId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public decimal ReturnQuantity { get; private set; }

    public decimal UnitPurchasePrice { get; private set; }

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

        // Approved OQ-03: ReturnAmount = ReturnQuantity × OriginalInvoiceLineUnitPurchasePrice.
        var returnAmount = MoneyValidation.Round2(returnQuantity * originalInvoiceLineUnitPurchasePrice);
        if (returnAmount > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(originalInvoiceLineUnitPurchasePrice),
                "Return amount exceeds the maximum supported decimal(18,2) value.");
        }

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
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
            returnAmount,
            normalizedNotes);
    }
}
