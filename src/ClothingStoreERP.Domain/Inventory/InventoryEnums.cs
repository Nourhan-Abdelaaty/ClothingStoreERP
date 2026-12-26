namespace ClothingStoreERP.Domain.Inventory;

public enum StockMovementType
{
    OpeningBalance = 1,
    ManualAdjustment = 2,
    PurchaseReceipt = 3,
    PurchaseReturn = 4,
    SalesIssue = 5,
    SalesReturn = 6,
    TransferOut = 7,
    TransferIn = 8
}

public enum StockMovementDirection
{
    Increase = 1,
    Decrease = 2
}

public enum StockMovementSource
{
    OpeningBalance = 1,
    ManualAdjustment = 2,
    Stocktake = 3,
    PurchaseInvoice = 4,
    PurchaseReturn = 5,
    SalesInvoice = 6,
    SalesReturn = 7,
    StockTransfer = 8
}

public enum StocktakeStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}

public enum StockTransferStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}

/// <summary>
/// Optional classification for ManualAdjustment Decrease movements (ACC-OQ-10).
/// Routes Shortage (default) to 5210 and WriteOff to 5200 in Phase 9 without a separate Write-Off workflow.
/// </summary>
public enum AdjustmentCategory
{
    Shortage = 1,
    WriteOff = 2
}
