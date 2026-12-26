namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;

internal static class InventoryModelConstants
{
    public const string NormalizedCodeColumn = "NormalizedCode";
    public const string NormalizedComparisonCollation = "Latin1_General_100_BIN2";
    public const string RowVersionColumn = "RowVersion";

    public const string WarehousesTable = "Warehouses";
    public const string StockBalancesTable = "StockBalances";
    public const string StockMovementsTable = "StockMovements";
    public const string OpeningBalanceBatchesTable = "OpeningBalanceBatches";
    public const string StocktakeSessionsTable = "StocktakeSessions";
    public const string StocktakeLinesTable = "StocktakeLines";
    public const string StockTransfersTable = "StockTransfers";
    public const string StockTransferLinesTable = "StockTransferLines";

    public const string WarehouseCodeUniqueIndex = "IX_Warehouses_NormalizedCode";
    public const string WarehouseIsDefaultUniqueIndex = "IX_Warehouses_IsDefault";
    public const string WarehouseResponsibleUserIdIndex = "IX_Warehouses_ResponsibleUserId";
    public const string StockBalanceWarehouseVariantUniqueIndex = "UX_StockBalances_WarehouseId_ProductVariantId";
    public const string StockBalanceProductWarehouseIndex = "IX_StockBalances_ProductId_WarehouseId";
    public const string StockMovementOpeningBalanceUniqueIndex = "UX_StockMovements_OpeningBalance_Warehouse_Variant";
    public const string StockMovementVariantDateIndex = "IX_StockMovements_WarehouseId_ProductVariantId_OccurredAtUtc";
    public const string StockMovementProductDateIndex = "IX_StockMovements_WarehouseId_ProductId_OccurredAtUtc";
    public const string StockMovementBatchIndex = "IX_StockMovements_OpeningBalanceBatchId";
    public const string StockMovementStocktakeIndex = "IX_StockMovements_StocktakeSessionId";
    public const string StockMovementPurchaseInvoiceUniqueIndex = "UX_StockMovements_PurchaseInvoice_Warehouse_Variant";
    public const string StockMovementPurchaseReturnUniqueIndex = "UX_StockMovements_PurchaseReturn_Warehouse_Variant";
    public const string StockMovementSalesInvoiceUniqueIndex = "UX_StockMovements_SalesInvoice_Warehouse_Variant";
    public const string StockMovementSalesReturnUniqueIndex = "UX_StockMovements_SalesReturn_Warehouse_Variant";
    public const string StockMovementTransferOutUniqueIndex = "UX_StockMovements_TransferOut_Warehouse_Variant";
    public const string StockMovementTransferInUniqueIndex = "UX_StockMovements_TransferIn_Warehouse_Variant";
    public const string StockMovementTransferIndex = "IX_StockMovements_StockTransferId";
    public const string StockTransferNumberUniqueIndex = "IX_StockTransfers_TransferNumber";
    public const string StockTransferStatusDateIndex = "IX_StockTransfers_Status_TransferDate";
    public const string StockTransferLineTransferVariantUniqueIndex = "UX_StockTransferLines_StockTransferId_ProductVariantId";
    public const string OpeningBalanceBatchNumberUniqueIndex = "IX_OpeningBalanceBatches_BatchNumber";
    public const string OpeningBalanceBatchPostedAtIndex = "IX_OpeningBalanceBatches_PostedAtUtc";
    public const string StocktakeReferenceNumberUniqueIndex = "IX_StocktakeSessions_ReferenceNumber";
    public const string StocktakeStatusStartedAtIndex = "IX_StocktakeSessions_Status_StartedAtUtc";
    public const string StocktakeLineSessionVariantUniqueIndex = "UX_StocktakeLines_StocktakeSessionId_ProductVariantId";

    public const string StockBalanceNonNegativeCheckConstraint = "CK_StockBalances_QuantityOnHand_NonNegative";
    public const string StockBalanceRemainingValueNonNegativeCheckConstraint = "CK_StockBalances_RemainingValue_NonNegative";
    public const string StockBalanceZeroQtyZeroValueCheckConstraint = "CK_StockBalances_ZeroQuantity_ZeroValue";
    public const string StockMovementQuantityPositiveCheckConstraint = "CK_StockMovements_Quantity_Positive";
    public const string StockMovementBalanceAfterNonNegativeCheckConstraint = "CK_StockMovements_BalanceAfter_NonNegative";
    public const string StockMovementUnitCostNonNegativeCheckConstraint = "CK_StockMovements_UnitCostSnapshot_NonNegative";
    public const string StockMovementTotalCostNonNegativeCheckConstraint = "CK_StockMovements_TotalCost_NonNegative";
    public const string StockMovementValueBalanceAfterNonNegativeCheckConstraint = "CK_StockMovements_ValueBalanceAfter_NonNegative";
    public const string StocktakeLineSystemSnapshotNonNegativeCheckConstraint = "CK_StocktakeLines_SystemQuantitySnapshot_NonNegative";
    public const string StocktakeLinePhysicalQuantityNonNegativeCheckConstraint = "CK_StocktakeLines_PhysicalQuantity_NonNegative";
    public const string StocktakeLineTotalValueNonNegativeCheckConstraint = "CK_StocktakeLines_TotalValue_NonNegative";
}
