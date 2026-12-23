using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.UnitTests.Inventory;

public sealed class InventoryCostingTests
{
    private static readonly DateTimeOffset BaseUtc = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AccOq09_MixedCostPurchaseReturnSubtractsOriginalNetCostAndRecalculatesMwac()
    {
        var balance = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc);

        // Existing stock: 10 units x 80.00 = 800.00
        var r1 = balance.ApplyIncreaseWithValue(10m, 800.00m, BaseUtc);
        Assert.Equal(10m, r1.BalanceAfter);
        Assert.Equal(800.00m, r1.ValueBalanceAfter);
        Assert.Equal(80m, balance.CurrentUnitCost);

        // New receipt: 10 units x 90.00 net discounted cost = 900.00 -> 20 units, 1,700.00, MWAC = 85.00
        var r2 = balance.ApplyIncreaseWithValue(10m, 900.00m, BaseUtc);
        Assert.Equal(20m, r2.BalanceAfter);
        Assert.Equal(1700.00m, r2.ValueBalanceAfter);
        Assert.Equal(85.00m, balance.CurrentUnitCost);

        // Return 2 units from the 90.00-cost invoice: 2 x 90.00 = 180.00 (NOT 2 x 85.00 = 170.00; zero PPV).
        var ret = balance.ApplyDecreaseWithExactValue(2m, 180.00m, BaseUtc);
        Assert.Equal(18m, ret.BalanceAfter);
        Assert.Equal(180.00m, ret.TotalCost);
        Assert.Equal(90.00m, ret.UnitCostSnapshot);
        Assert.Equal(1520.00m, ret.ValueBalanceAfter);
        Assert.Equal(18m, balance.QuantityOnHand);
        Assert.Equal(1520.00m, balance.RemainingValue);
        Assert.Equal(84.44m, Math.Round(balance.CurrentUnitCost!.Value, 2, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void FullPrecisionMwacAndZeroQuantityResidualClearing()
    {
        var balance = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc);

        // 3 units for 10.00 total -> full-precision MWAC = 3.333333333...
        balance.ApplyIncreaseWithValue(3m, 10.00m, BaseUtc);

        // Issue 2 units -> 2 * (10 / 3) = 6.666666... -> Round2 AwayFromZero = 6.67; Remaining = 3.33
        var sale1 = balance.ApplyDecreaseAtCurrentMwac(2m, BaseUtc);
        Assert.Equal(6.67m, sale1.TotalCost);
        Assert.Equal(3.33m, sale1.ValueBalanceAfter);
        Assert.Equal(1m, sale1.BalanceAfter);

        // Final 1 unit clears RemainingValue to EXACT 0.00 (absorbs 3.33 residual).
        var sale2 = balance.ApplyDecreaseAtCurrentMwac(1m, BaseUtc);
        Assert.Equal(3.33m, sale2.TotalCost);
        Assert.Equal(0.00m, sale2.ValueBalanceAfter);
        Assert.Equal(0m, balance.QuantityOnHand);
        Assert.Equal(0.00m, balance.RemainingValue);
        Assert.Null(balance.CurrentUnitCost);
    }

    [Fact]
    public void NegativeValueAndResidualAtZeroQuantityAndLegacyUncostedStockAreBlocked()
    {
        // Case 1: Return deduction exceeds remaining value -> NegativeInventoryValueException.
        var pool = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 5m, initialValue: 100.00m);
        Assert.Throws<NegativeInventoryValueException>(() => pool.ApplyDecreaseWithExactValue(1m, 120.00m, BaseUtc));

        // Case 2: Exhausting last unit leaves non-zero residual -> NegativeInventoryValueException.
        Assert.Throws<NegativeInventoryValueException>(() => pool.ApplyDecreaseWithExactValue(5m, 90.00m, BaseUtc));

        // Case 3: Legacy uncosted stock (Qty > 0, RemainingValue == 0) is NEVER treated as free stock.
        var legacy = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 5m, initialValue: 0m);
        Assert.Throws<InvalidInventoryCostStateException>(() => legacy.ApplyDecreaseAtCurrentMwac(1m, BaseUtc));
        Assert.Throws<InvalidInventoryCostStateException>(() => legacy.ApplyIncreaseWithValue(2m, 100m, BaseUtc));
        Assert.Throws<InvalidInventoryCostStateException>(() => legacy.ApplyIncreaseAtCurrentMwac(1m, BaseUtc));
        Assert.Throws<InvalidInventoryCostStateException>(() => legacy.ApplyDecreaseWithExactValue(1m, 50m, BaseUtc));
    }

    [Fact]
    public void PurchaseInvoiceNetCostProrationAbsorbsPennyResidualOnLastLine()
    {
        var l1 = Guid.NewGuid();
        var l2 = Guid.NewGuid();
        var l3 = Guid.NewGuid();
        var netCosts = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            [(l1, 333.33m), (l2, 333.33m), (l3, 333.33m)],
            invoiceSubtotal: 999.99m,
            invoiceDiscountAmount: 100.00m,
            invoiceFinalTotal: 899.99m);

        Assert.Equal(899.99m, netCosts.Values.Sum());
    }

    [Fact]
    public void SalesReturnReversedCogsUsesOriginalCogsWithResidualAndBlocksWhenMissing()
    {
        // Missing original CogsAmount -> blocks (never silently falls back to current MWAC).
        Assert.Throws<OriginalCostUnavailableException>(() =>
            InventoryCosting.ComputeSalesReturnReversedCogs(null, 3m, 0m, 0m, 1m));

        // 3 units sold with 100.00 total COGS -> return 1 + 1 + 1 -> 33.33, 33.33, 33.34 = 100.00 exact.
        var c1 = InventoryCosting.ComputeSalesReturnReversedCogs(100.00m, 3m, 0m, 0m, 1m);
        var c2 = InventoryCosting.ComputeSalesReturnReversedCogs(100.00m, 3m, 1m, c1, 1m);
        var c3 = InventoryCosting.ComputeSalesReturnReversedCogs(100.00m, 3m, 2m, c1 + c2, 1m);
        Assert.Equal(33.33m, c1);
        Assert.Equal(33.33m, c2);
        Assert.Equal(33.34m, c3);
        Assert.Equal(100.00m, c1 + c2 + c3);
    }

    [Fact]
    public void CostSnapshotsOnMovementsAndSalesLinesAreWriteOnceImmutable()
    {
        var movement = StockMovement.CreateManualAdjustment(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1",
            StockMovementDirection.Decrease, 1m, 0m, "Damaged", BaseUtc, "user-1",
            cost: new StockMovementCostResult(0m, 50.00m, 50.00m, 0.00m),
            adjustmentCategory: AdjustmentCategory.WriteOff);
        Assert.Equal(50.00m, movement.UnitCostSnapshot);
        Assert.Equal(50.00m, movement.TotalCost);
        Assert.Equal(0.00m, movement.ValueBalanceAfter);
        Assert.Equal(AdjustmentCategory.WriteOff, movement.AdjustmentCategory);

        var saleLine = SalesInvoiceLine.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1", "Shirt", 1m, 120m);
        saleLine.RecordCogsAmount(50.00m);
        Assert.Equal(50.00m, saleLine.CogsAmount);
        Assert.Throws<InvalidOperationException>(() => saleLine.RecordCogsAmount(60.00m));

        var retLine = SalesReturnLine.Create(Guid.NewGuid(), saleLine.Id, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 120m);
        retLine.RecordReversedCogsAmount(50.00m);
        Assert.Equal(50.00m, retLine.ReversedCogsAmount);
        Assert.Throws<InvalidOperationException>(() => retLine.RecordReversedCogsAmount(40.00m));
    }

    [Fact]
    public async Task InventoryUseCasesRequireTotalValueOnOpeningAndIncreaseAndValidateCategory()
    {
        var useCases = new InventoryUseCases(new ThrowingInventoryStore(), TimeProvider.System);
        var variantId = Guid.NewGuid();

        var missingIncValue = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Increase, 2m, "Found stock"),
            "admin-1");
        Assert.Equal(InventoryOutcome.ValidationFailed, missingIncValue.Outcome);
        Assert.Contains(missingIncValue.Errors!, e => e.Code == "CostBasisRequired");

        var badCategory = await useCases.PostManualAdjustmentAsync(
            new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 1m, "Lost", AdjustmentCategory: (AdjustmentCategory)99),
            "admin-1");
        Assert.Equal(InventoryOutcome.ValidationFailed, badCategory.Outcome);
        Assert.Contains(badCategory.Errors!, e => e.Code == "InvalidAdjustmentCategory");

        var missingObValue = await useCases.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(variantId, 5m, TotalValue: null)]),
            "admin-1");
        Assert.Equal(InventoryOutcome.ValidationFailed, missingObValue.Outcome);
        Assert.Contains(missingObValue.Errors!, e => e.Code == "CostBasisRequired");
    }

    private sealed class ThrowingInventoryStore : IInventoryStore
    {
        public Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(StockBalanceSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<ProductStockResult>> GetProductStockAsync(Guid productId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(Guid variantId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(int pageNumber, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(Guid batchId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(StocktakeStatus? status, int pageNumber, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> ExecuteManualAdjustmentAsync(ManualAdjustmentInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> ExecuteOpeningBalanceBatchAsync(CreateOpeningBalanceBatchInput input, string performedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(CreateStocktakeInput input, string startedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SaveStocktakeCountsAsync(SaveStocktakeCountsInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> RefreshStocktakeSnapshotsAsync(Guid sessionId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> ExecuteStocktakePostingAsync(Guid sessionId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> CancelStocktakeAsync(Guid sessionId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
