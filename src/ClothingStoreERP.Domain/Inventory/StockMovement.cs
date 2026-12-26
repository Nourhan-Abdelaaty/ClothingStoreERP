namespace ClothingStoreERP.Domain.Inventory;

public sealed class StockMovement
{
    public const int SkuSnapshotMaxLength = 200;
    public const int ReasonMaxLength = 200;
    public const int NotesMaxLength = 1000;
    public const int PerformedByUserIdMaxLength = 450;

    public const string DefaultOpeningBalanceReason = "Opening balance";
    public const string DefaultStocktakeVarianceReason = "Stocktake variance";
    public const string DefaultPurchaseReceiptReason = "Purchase invoice receipt";
    public const string DefaultPurchaseReturnReason = "Purchase return";
    public const string DefaultSalesIssueReason = "Sales invoice issue";
    public const string DefaultSalesReturnReason = "Sales return";
    public const string DefaultTransferOutReason = "Stock transfer out";
    public const string DefaultTransferInReason = "Stock transfer in";

    private StockMovement()
    {
        SkuSnapshot = null!;
        Reason = null!;
        PerformedByUserId = null!;
    }

    private StockMovement(
        Guid id,
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        StockMovementType movementType,
        StockMovementDirection direction,
        decimal quantity,
        decimal balanceAfter,
        StockMovementSource sourceType,
        string reason,
        string? notes,
        Guid? openingBalanceBatchId,
        Guid? stocktakeSessionId,
        Guid? purchaseInvoiceId,
        Guid? purchaseReturnId,
        Guid? salesInvoiceId,
        Guid? salesReturnId,
        Guid? stockTransferId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
    {
        Id = id;
        WarehouseId = warehouseId;
        ProductId = productId;
        ProductVariantId = productVariantId;
        SkuSnapshot = skuSnapshot;
        MovementType = movementType;
        Direction = direction;
        Quantity = quantity;
        BalanceAfter = balanceAfter;
        SourceType = sourceType;
        Reason = reason;
        Notes = notes;
        OpeningBalanceBatchId = openingBalanceBatchId;
        StocktakeSessionId = stocktakeSessionId;
        PurchaseInvoiceId = purchaseInvoiceId;
        PurchaseReturnId = purchaseReturnId;
        SalesInvoiceId = salesInvoiceId;
        SalesReturnId = salesReturnId;
        StockTransferId = stockTransferId;
        OccurredAtUtc = occurredAtUtc;
        PerformedByUserId = performedByUserId;
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public Guid ProductVariantId { get; private set; }

    public string SkuSnapshot { get; private set; }

    public StockMovementType MovementType { get; private set; }

    public StockMovementDirection Direction { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal BalanceAfter { get; private set; }

    public StockMovementSource SourceType { get; private set; }

    public string Reason { get; private set; }

    public string? Notes { get; private set; }

    public Guid? OpeningBalanceBatchId { get; private set; }

    public Guid? StocktakeSessionId { get; private set; }

    public Guid? PurchaseInvoiceId { get; private set; }

    public Guid? PurchaseReturnId { get; private set; }

    public Guid? SalesInvoiceId { get; private set; }

    public Guid? SalesReturnId { get; private set; }

    public Guid? StockTransferId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public decimal? UnitCostSnapshot { get; private set; }

    public decimal? TotalCost { get; private set; }

    public decimal? ValueBalanceAfter { get; private set; }

    public AdjustmentCategory? AdjustmentCategory { get; private set; }

    public decimal SignedQuantityDelta =>
        Direction == StockMovementDirection.Increase ? Quantity : -Quantity;

    private static StockMovement ApplyInitialCost(
        StockMovement movement,
        StockMovementCostResult? cost,
        AdjustmentCategory? adjustmentCategory = null)
    {
        if (adjustmentCategory.HasValue && !Enum.IsDefined(adjustmentCategory.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(adjustmentCategory), "Invalid adjustment category.");
        }

        if (cost is not null)
        {
            if (cost.UnitCostSnapshot < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(cost), "Unit cost snapshot cannot be negative.");
            }

            if (cost.TotalCost < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(cost), "Total cost cannot be negative.");
            }

            if (cost.ValueBalanceAfter < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(cost), "Value balance after cannot be negative.");
            }

            movement.UnitCostSnapshot = Math.Round(cost.UnitCostSnapshot, 6, MidpointRounding.AwayFromZero);
            movement.TotalCost = Math.Round(cost.TotalCost, 2, MidpointRounding.AwayFromZero);
            movement.ValueBalanceAfter = Math.Round(cost.ValueBalanceAfter, 2, MidpointRounding.AwayFromZero);
        }

        movement.AdjustmentCategory = adjustmentCategory;
        return movement;
    }

    public static StockMovement CreateOpeningBalance(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid openingBalanceBatchId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (openingBalanceBatchId == Guid.Empty)
        {
            throw new ArgumentException("Opening Balance Batch ID cannot be empty.", nameof(openingBalanceBatchId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultOpeningBalanceReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.OpeningBalance,
            StockMovementDirection.Increase,
            quantity,
            balanceAfter,
            StockMovementSource.OpeningBalance,
            resolvedReason,
            notes,
            openingBalanceBatchId,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreateManualAdjustment(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        StockMovementDirection direction,
        decimal quantity,
        decimal balanceAfter,
        string reason,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null,
        StockMovementCostResult? cost = null,
        AdjustmentCategory? adjustmentCategory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.ManualAdjustment,
            direction,
            quantity,
            balanceAfter,
            StockMovementSource.ManualAdjustment,
            reason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost, adjustmentCategory);
    }

    public static StockMovement CreateStocktakeVariance(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        StockMovementDirection direction,
        decimal quantity,
        decimal balanceAfter,
        Guid stocktakeSessionId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (stocktakeSessionId == Guid.Empty)
        {
            throw new ArgumentException("Stocktake Session ID cannot be empty.", nameof(stocktakeSessionId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultStocktakeVarianceReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.ManualAdjustment,
            direction,
            quantity,
            balanceAfter,
            StockMovementSource.Stocktake,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreatePurchaseReceipt(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid purchaseInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (purchaseInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(purchaseInvoiceId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultPurchaseReceiptReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.PurchaseReceipt,
            StockMovementDirection.Increase,
            quantity,
            balanceAfter,
            StockMovementSource.PurchaseInvoice,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreatePurchaseReturn(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid purchaseReturnId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (purchaseReturnId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Return ID cannot be empty.", nameof(purchaseReturnId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultPurchaseReturnReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.PurchaseReturn,
            StockMovementDirection.Decrease,
            quantity,
            balanceAfter,
            StockMovementSource.PurchaseReturn,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreateSalesIssue(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid salesInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultSalesIssueReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.SalesIssue,
            StockMovementDirection.Decrease,
            quantity,
            balanceAfter,
            StockMovementSource.SalesInvoice,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId,
            salesReturnId: null,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreateSalesReturn(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid salesReturnId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (salesReturnId == Guid.Empty)
        {
            throw new ArgumentException("Sales Return ID cannot be empty.", nameof(salesReturnId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultSalesReturnReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.SalesReturn,
            StockMovementDirection.Increase,
            quantity,
            balanceAfter,
            StockMovementSource.SalesReturn,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId,
            stockTransferId: null,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreateTransferOut(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid stockTransferId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (stockTransferId == Guid.Empty)
        {
            throw new ArgumentException("Stock Transfer ID cannot be empty.", nameof(stockTransferId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultTransferOutReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.TransferOut,
            StockMovementDirection.Decrease,
            quantity,
            balanceAfter,
            StockMovementSource.StockTransfer,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId,
            occurredAtUtc,
            performedByUserId), cost);
    }

    public static StockMovement CreateTransferIn(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        decimal quantity,
        decimal balanceAfter,
        Guid stockTransferId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? reason = null,
        string? notes = null,
        StockMovementCostResult? cost = null)
    {
        if (stockTransferId == Guid.Empty)
        {
            throw new ArgumentException("Stock Transfer ID cannot be empty.", nameof(stockTransferId));
        }

        var resolvedReason = string.IsNullOrWhiteSpace(reason) ? DefaultTransferInReason : reason;

        return ApplyInitialCost(CreateInternal(
            warehouseId,
            productId,
            productVariantId,
            skuSnapshot,
            StockMovementType.TransferIn,
            StockMovementDirection.Increase,
            quantity,
            balanceAfter,
            StockMovementSource.StockTransfer,
            resolvedReason,
            notes,
            openingBalanceBatchId: null,
            stocktakeSessionId: null,
            purchaseInvoiceId: null,
            purchaseReturnId: null,
            salesInvoiceId: null,
            salesReturnId: null,
            stockTransferId,
            occurredAtUtc,
            performedByUserId), cost);
    }

    private static StockMovement CreateInternal(
        Guid warehouseId,
        Guid productId,
        Guid productVariantId,
        string skuSnapshot,
        StockMovementType movementType,
        StockMovementDirection direction,
        decimal quantity,
        decimal balanceAfter,
        StockMovementSource sourceType,
        string reason,
        string? notes,
        Guid? openingBalanceBatchId,
        Guid? stocktakeSessionId,
        Guid? purchaseInvoiceId,
        Guid? purchaseReturnId,
        Guid? salesInvoiceId,
        Guid? salesReturnId,
        Guid? stockTransferId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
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

        ArgumentException.ThrowIfNullOrWhiteSpace(skuSnapshot);
        var trimmedSkuSnapshot = skuSnapshot.Trim();
        if (trimmedSkuSnapshot.Length > SkuSnapshotMaxLength)
        {
            throw new ArgumentException($"SKU snapshot cannot exceed {SkuSnapshotMaxLength} characters.", nameof(skuSnapshot));
        }

        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "Invalid stock movement direction.");
        }

        QuantityValidation.EnsurePositive(quantity, nameof(quantity));
        QuantityValidation.EnsureNonNegative(balanceAfter, nameof(balanceAfter));

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > ReasonMaxLength)
        {
            throw new ArgumentException($"Reason cannot exceed {ReasonMaxLength} characters.", nameof(reason));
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

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > PerformedByUserIdMaxLength)
        {
            throw new ArgumentException($"Performed-by user ID cannot exceed {PerformedByUserIdMaxLength} characters.", nameof(performedByUserId));
        }

        return new StockMovement(
            Guid.NewGuid(),
            warehouseId,
            productId,
            productVariantId,
            trimmedSkuSnapshot,
            movementType,
            direction,
            quantity,
            balanceAfter,
            sourceType,
            trimmedReason,
            normalizedNotes,
            openingBalanceBatchId,
            stocktakeSessionId,
            purchaseInvoiceId,
            purchaseReturnId,
            salesInvoiceId,
            salesReturnId,
            stockTransferId,
            occurredAtUtc,
            trimmedUserId);
    }
}
