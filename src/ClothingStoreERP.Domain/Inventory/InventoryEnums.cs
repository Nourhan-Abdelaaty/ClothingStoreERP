namespace ClothingStoreERP.Domain.Inventory;

public enum StockMovementType
{
    OpeningBalance = 1,
    ManualAdjustment = 2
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
    Stocktake = 3
}

public enum StocktakeStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}
