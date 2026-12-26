using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Inventory;

public sealed class StockTransferLine
{
    public const int SkuSnapshotMaxLength = 200;
    public const int NotesMaxLength = 500;

    private StockTransferLine()
    {
        SkuSnapshot = null!;
    }

    private StockTransferLine(
        Guid id,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        string? notes)
    {
        Id = id;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        Quantity = quantity;
        Notes = notes;
    }

    public Guid Id { get; private set; }

    public Guid StockTransferId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal? UnitCostSnapshot { get; private set; }

    public decimal? TotalCost { get; private set; }

    public string? Notes { get; private set; }

    public static StockTransferLine Create(
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        string? notes = null)
    {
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

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        return new StockTransferLine(
            Guid.NewGuid(),
            productId,
            productVariantId,
            trimmedSku,
            quantity,
            normalizedNotes);
    }

    internal void AssignTransfer(Guid stockTransferId)
    {
        if (stockTransferId == Guid.Empty)
        {
            throw new ArgumentException("Stock transfer ID cannot be empty.", nameof(stockTransferId));
        }

        StockTransferId = stockTransferId;
    }

    public void ApplyPostedCost(decimal unitCostSnapshot, decimal totalCost)
    {
        if (unitCostSnapshot < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(unitCostSnapshot), "Unit cost snapshot cannot be negative.");
        }

        MoneyValidation.EnsureNonNegative(totalCost, nameof(totalCost));
        UnitCostSnapshot = Math.Round(unitCostSnapshot, 6, MidpointRounding.AwayFromZero);
        TotalCost = MoneyValidation.Round2(totalCost);
    }
}
