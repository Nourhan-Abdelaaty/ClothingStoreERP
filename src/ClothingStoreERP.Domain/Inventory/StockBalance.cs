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
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        WarehouseId = warehouseId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        QuantityOnHand = quantityOnHand;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public decimal QuantityOnHand { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static StockBalance Create(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        DateTimeOffset updatedAtUtc,
        decimal initialQuantity = 0m)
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

        return new StockBalance(
            Guid.NewGuid(),
            warehouseId,
            productId,
            productVariantId,
            initialQuantity,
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
}
