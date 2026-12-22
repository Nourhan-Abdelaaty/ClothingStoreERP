using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Inventory;

public sealed class InsufficientStockException : InvalidOperationException
{
    public InsufficientStockException(decimal requestedQuantity, decimal availableQuantity)
        : base($"Insufficient stock. Requested: {requestedQuantity}, available: {availableQuantity}.")
    {
        RequestedQuantity = requestedQuantity;
        AvailableQuantity = availableQuantity;
    }

    public decimal RequestedQuantity { get; }

    public decimal AvailableQuantity { get; }
}

public sealed class StockBalance
{
    private StockBalance()
    {
    }

    private StockBalance(
        Guid id,
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        decimal quantityOnHand,
        decimal remainingValue,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        WarehouseId = warehouseId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        QuantityOnHand = quantityOnHand;
        RemainingValue = remainingValue;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public decimal QuantityOnHand { get; private set; }

    /// <summary>
    /// Total net MWAC pool carrying value in EGP (decimal(18,2)).
    /// Always >= 0 and strictly 0.00 when QuantityOnHand == 0.
    /// </summary>
    public decimal RemainingValue { get; private set; }

    /// <summary>
    /// Full-precision Moving Weighted Average Cost (RemainingValue / QuantityOnHand) when stock is positive; null when zero.
    /// Never rounded prematurely before computing movement values.
    /// </summary>
    public decimal? CurrentUnitCost => QuantityOnHand > 0m ? RemainingValue / QuantityOnHand : null;

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static StockBalance Create(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        DateTimeOffset updatedAtUtc,
        decimal initialQuantity = 0m,
        decimal initialValue = 0m)
    {
        if (warehouseId == Guid.Empty)
        {
            throw new ArgumentException("Warehouse ID cannot be empty.", nameof(warehouseId));
        }

        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Product ID cannot be empty.", nameof(productId));
        }

        if (productVariantId == Guid.Empty)
        {
            throw new ArgumentException("Product Variant ID cannot be empty.", nameof(productVariantId));
        }

        QuantityValidation.EnsureNonNegative(initialQuantity, nameof(initialQuantity));
        MoneyValidation.EnsureNonNegative(initialValue, nameof(initialValue));

        if (initialQuantity == 0m && initialValue != 0m)
        {
            throw new NegativeInventoryValueException(0m, -initialValue, 0m);
        }

        return new StockBalance(
            Guid.NewGuid(),
            warehouseId,
            productId,
            productVariantId,
            initialQuantity,
            MoneyValidation.Round2(initialValue),
            updatedAtUtc);
    }

    public decimal ApplyMovement(StockMovementDirection direction, decimal quantity, DateTimeOffset timestampUtc)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "Invalid stock movement direction.");
        }

        QuantityValidation.EnsurePositive(quantity, nameof(quantity));

        decimal newQuantity;
        if (direction == StockMovementDirection.Increase)
        {
            if (quantity > QuantityValidation.MaxValue - QuantityOnHand)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(quantity),
                    "Resulting stock balance exceeds the maximum supported decimal(18,3) value.");
            }

            newQuantity = QuantityOnHand + quantity;
        }
        else
        {
            if (quantity > QuantityOnHand)
            {
                throw new InsufficientStockException(quantity, QuantityOnHand);
            }

            newQuantity = QuantityOnHand - quantity;
        }

        QuantityOnHand = newQuantity;
        UpdatedAtUtc = timestampUtc;

        return QuantityOnHand;
    }

    /// <summary>
    /// Increases quantity and blends the exact net acquisition/total value into the MWAC pool.
    /// Rejects blending into a legacy uncosted stock pool (QuantityOnHand &gt; 0 and RemainingValue == 0).
    /// </summary>
    public StockMovementCostResult ApplyIncreaseWithValue(
        decimal quantity,
        decimal totalValue,
        DateTimeOffset timestampUtc)
    {
        QuantityValidation.EnsurePositive(quantity, nameof(quantity));
        MoneyValidation.EnsureNonNegative(totalValue, nameof(totalValue));

        if (QuantityOnHand > 0m && RemainingValue <= 0m)
        {
            throw new InvalidInventoryCostStateException(
                "Cannot blend costed receipt into uncosted legacy stock with positive quantity and zero remaining value.");
        }

        if (quantity > QuantityValidation.MaxValue - QuantityOnHand)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                "Resulting stock balance exceeds the maximum supported decimal(18,3) value.");
        }

        var roundedValueIn = MoneyValidation.Round2(totalValue);
        if (roundedValueIn > MoneyValidation.MaxValue - RemainingValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(totalValue),
                "Resulting inventory value exceeds the maximum supported decimal(18,2) value.");
        }

        QuantityOnHand += quantity;
        RemainingValue = MoneyValidation.Round2(RemainingValue + roundedValueIn);
        UpdatedAtUtc = timestampUtc;

        var impliedUnitCost = Math.Round(roundedValueIn / quantity, 6, MidpointRounding.AwayFromZero);
        return new StockMovementCostResult(QuantityOnHand, impliedUnitCost, roundedValueIn, RemainingValue);
    }

    /// <summary>
    /// Increases quantity at the current pooled MWAC (used for stocktake surplus when SystemQty &gt; 0).
    /// </summary>
    public StockMovementCostResult ApplyIncreaseAtCurrentMwac(
        decimal quantity,
        DateTimeOffset timestampUtc)
    {
        QuantityValidation.EnsurePositive(quantity, nameof(quantity));

        if (QuantityOnHand <= 0m || RemainingValue <= 0m)
        {
            throw new InvalidInventoryCostStateException(
                "Current MWAC is unavailable because quantity or remaining value is zero.");
        }

        var fullPrecisionMwac = RemainingValue / QuantityOnHand;
        var valueIn = MoneyValidation.Round2(quantity * fullPrecisionMwac);
        return ApplyIncreaseWithValue(quantity, valueIn, timestampUtc);
    }

    /// <summary>
    /// Decreases quantity at full-precision current pooled MWAC.
    /// Zero-quantity residual rule: taking QuantityOnHand to 0 absorbs the entire RemainingValue so it clears to 0.00.
    /// </summary>
    public StockMovementCostResult ApplyDecreaseAtCurrentMwac(
        decimal quantity,
        DateTimeOffset timestampUtc)
    {
        QuantityValidation.EnsurePositive(quantity, nameof(quantity));

        if (quantity > QuantityOnHand)
        {
            throw new InsufficientStockException(quantity, QuantityOnHand);
        }

        if (RemainingValue <= 0m)
        {
            throw new InvalidInventoryCostStateException(
                "Cannot deduct uncosted stock with positive quantity and zero remaining value. Cost basis must be established first.");
        }

        var newQuantity = QuantityOnHand - quantity;
        var fullPrecisionMwac = RemainingValue / QuantityOnHand;
        decimal costOut;
        decimal newValue;

        if (newQuantity == 0m)
        {
            // Zero-quantity residual rule: clear RemainingValue to exact 0.00.
            costOut = RemainingValue;
            newValue = 0m;
        }
        else
        {
            costOut = MoneyValidation.Round2(quantity * fullPrecisionMwac);
            newValue = MoneyValidation.Round2(RemainingValue - costOut);
            if (newValue < 0m)
            {
                throw new NegativeInventoryValueException(RemainingValue, costOut, newQuantity);
            }
        }

        var unitCostSnapshot = Math.Round(fullPrecisionMwac, 6, MidpointRounding.AwayFromZero);
        QuantityOnHand = newQuantity;
        RemainingValue = newValue;
        UpdatedAtUtc = timestampUtc;

        return new StockMovementCostResult(QuantityOnHand, unitCostSnapshot, costOut, RemainingValue);
    }

    /// <summary>
    /// Decreases quantity by an exact original net cost (ACC-OQ-09 Purchase Returns — never pooled MWAC, zero PPV).
    /// Blocks if RemainingValue would become negative or if RemainingQty == 0 leaves a non-zero residual value.
    /// </summary>
    public StockMovementCostResult ApplyDecreaseWithExactValue(
        decimal quantity,
        decimal exactCostOut,
        DateTimeOffset timestampUtc)
    {
        QuantityValidation.EnsurePositive(quantity, nameof(quantity));
        MoneyValidation.EnsureNonNegative(exactCostOut, nameof(exactCostOut));

        if (quantity > QuantityOnHand)
        {
            throw new InsufficientStockException(quantity, QuantityOnHand);
        }

        if (RemainingValue <= 0m && exactCostOut > 0m)
        {
            throw new InvalidInventoryCostStateException(
                "Cannot return costed goods against uncosted stock with zero remaining value.");
        }

        var newQuantity = QuantityOnHand - quantity;
        var roundedCostOut = MoneyValidation.Round2(exactCostOut);
        var newValue = MoneyValidation.Round2(RemainingValue - roundedCostOut);

        if (newValue < 0m || (newQuantity == 0m && newValue != 0m))
        {
            throw new NegativeInventoryValueException(RemainingValue, roundedCostOut, newQuantity);
        }

        var unitCostSnapshot = Math.Round(roundedCostOut / quantity, 6, MidpointRounding.AwayFromZero);
        QuantityOnHand = newQuantity;
        RemainingValue = newValue;
        UpdatedAtUtc = timestampUtc;

        return new StockMovementCostResult(QuantityOnHand, unitCostSnapshot, roundedCostOut, RemainingValue);
    }
}
