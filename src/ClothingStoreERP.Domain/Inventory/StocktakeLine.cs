namespace ClothingStoreERP.Domain.Inventory;

public sealed class StocktakeLine
{
    public const int NotesMaxLength = 500;

    private StocktakeLine()
    {
    }

    private StocktakeLine(
        Guid id,
        Guid stocktakeSessionId,
        Guid productId,
        Guid productVariantId,
        decimal systemQuantitySnapshot,
        decimal? physicalQuantity,
        string? notes)
    {
        Id = id;
        StocktakeSessionId = stocktakeSessionId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SystemQuantitySnapshot = systemQuantitySnapshot;
        PhysicalQuantity = physicalQuantity;
        Notes = notes;
    }

    public Guid Id { get; private set; }

    public Guid StocktakeSessionId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public decimal SystemQuantitySnapshot { get; private set; }

    public decimal? PhysicalQuantity { get; private set; }

    public Guid? AdjustmentMovementId { get; private set; }

    public decimal? TotalValue { get; private set; }

    public string? Notes { get; private set; }

    public decimal? VarianceQuantity =>
        PhysicalQuantity.HasValue ? PhysicalQuantity.Value - SystemQuantitySnapshot : null;

    public static StocktakeLine Create(
        Guid stocktakeSessionId,
        Guid productId,
        Guid productVariantId,
        decimal systemQuantitySnapshot,
        decimal? physicalQuantity = null,
        string? notes = null)
    {
        if (stocktakeSessionId == Guid.Empty)
        {
            throw new ArgumentException("Stocktake Session ID cannot be empty.", nameof(stocktakeSessionId));
        }

        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Product ID cannot be empty.", nameof(productId));
        }

        if (productVariantId == Guid.Empty)
        {
            throw new ArgumentException("Product Variant ID cannot be empty.", nameof(productVariantId));
        }

        QuantityValidation.EnsureNonNegative(systemQuantitySnapshot, nameof(systemQuantitySnapshot));

        if (physicalQuantity.HasValue)
        {
            QuantityValidation.EnsureNonNegative(physicalQuantity.Value, nameof(physicalQuantity));
        }

        var normalizedNotes = NormalizeOptionalNotes(notes);

        return new StocktakeLine(
            Guid.NewGuid(),
            stocktakeSessionId,
            productId,
            productVariantId,
            systemQuantitySnapshot,
            physicalQuantity,
            normalizedNotes);
    }

    internal void RecordCount(decimal systemQuantitySnapshot, decimal physicalQuantity, string? notes, decimal? totalValue = null)
    {
        QuantityValidation.EnsureNonNegative(systemQuantitySnapshot, nameof(systemQuantitySnapshot));
        QuantityValidation.EnsureNonNegative(physicalQuantity, nameof(physicalQuantity));
        if (totalValue.HasValue && totalValue.Value < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(totalValue), "Total value cannot be negative.");
        }

        SystemQuantitySnapshot = systemQuantitySnapshot;
        PhysicalQuantity = physicalQuantity;
        TotalValue = totalValue.HasValue ? Math.Round(totalValue.Value, 2, MidpointRounding.AwayFromZero) : null;
        Notes = NormalizeOptionalNotes(notes);
    }

    internal void RefreshSystemSnapshot(decimal systemQuantitySnapshot)
    {
        QuantityValidation.EnsureNonNegative(systemQuantitySnapshot, nameof(systemQuantitySnapshot));
        SystemQuantitySnapshot = systemQuantitySnapshot;
    }

    internal void LinkAdjustmentMovement(Guid adjustmentMovementId)
    {
        if (adjustmentMovementId == Guid.Empty)
        {
            throw new ArgumentException("Adjustment Movement ID cannot be empty.", nameof(adjustmentMovementId));
        }

        AdjustmentMovementId = adjustmentMovementId;
    }

    private static string? NormalizeOptionalNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmedNotes = notes.Trim();
        if (trimmedNotes.Length > NotesMaxLength)
        {
            throw new ArgumentException($"Line notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
        }

        return trimmedNotes;
    }
}
