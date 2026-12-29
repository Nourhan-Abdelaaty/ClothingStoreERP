using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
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
    public void NegativeValueAndResidualAtZeroQuantityAndZeroQtyMwacRemainBlocked()
    {
        // Case 1: Return deduction exceeds remaining value -> NegativeInventoryValueException.
        var pool = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 5m, initialValue: 100.00m);
        Assert.Throws<NegativeInventoryValueException>(() => pool.ApplyDecreaseWithExactValue(1m, 120.00m, BaseUtc));

        // Case 2: Exhausting last unit leaves non-zero residual -> NegativeInventoryValueException.
        Assert.Throws<NegativeInventoryValueException>(() => pool.ApplyDecreaseWithExactValue(5m, 90.00m, BaseUtc));

        // Case 3: Negative quantity / negative value rejected; zero qty with non-zero value rejected.
        Assert.Throws<NegativeInventoryValueException>(() =>
            StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 0m, initialValue: 50.00m));
        Assert.ThrowsAny<ArgumentException>(() => pool.ApplyIncreaseWithValue(0m, 10.00m, BaseUtc));
        Assert.ThrowsAny<ArgumentException>(() => pool.ApplyIncreaseWithValue(-1m, 10.00m, BaseUtc));
        Assert.ThrowsAny<ArgumentException>(() => pool.ApplyIncreaseWithValue(1m, -0.01m, BaseUtc));
        Assert.ThrowsAny<ArgumentException>(() => pool.ApplyDecreaseAtCurrentMwac(0m, BaseUtc));
        Assert.Throws<InsufficientStockException>(() => pool.ApplyDecreaseAtCurrentMwac(10m, BaseUtc));

        // Case 4: ApplyIncreaseAtCurrentMwac with zero quantity still throws InvalidInventoryCostStateException.
        var empty = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 0m, initialValue: 0m);
        Assert.Throws<InvalidInventoryCostStateException>(() => empty.ApplyIncreaseAtCurrentMwac(1m, BaseUtc));

        // Case 5: Positive exact-cost deduction from zero-value stock remains blocked.
        var zeroCost = StockBalance.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), BaseUtc, initialQuantity: 5m, initialValue: 0m);
        Assert.Throws<InvalidInventoryCostStateException>(() => zeroCost.ApplyDecreaseWithExactValue(1m, 50m, BaseUtc));
    }

    [Fact]
    public void ProratePurchaseInvoiceNetCosts_ExtremeSmallTrailingLine_NeverThrowsOrExceedsLineTotal()
    {
        // Case 1: 6 x 100.00 + 1 x 0.01 (Subtotal = 600.01), Discount = 200.00 (FinalTotal = 400.01).
        // Previously crashed with InvalidOperationException when the 0.01 line sorted last by Guid.
        var ids1 = Enumerable.Range(1, 7).Select(i => Guid.Parse($"00000000-0000-0000-0000-00000000000{i}")).ToArray();
        var lines1 = new List<(Guid LineId, decimal LineTotal)>
        {
            (ids1[0], 100m), (ids1[1], 100m), (ids1[2], 100m),
            (ids1[3], 100m), (ids1[4], 100m), (ids1[5], 100m),
            (ids1[6], 0.01m)
        };
        var res1 = InventoryCosting.ProratePurchaseInvoiceNetCosts(lines1, 600.01m, 200.00m, 400.01m);
        Assert.Equal(400.01m, res1.Values.Sum());
        foreach (var (lineId, lineTotal) in lines1)
        {
            Assert.InRange(res1[lineId], 0m, lineTotal);
        }

        // Case 2: 4 x 100.00 + 1 x 0.01 (Subtotal = 400.01), Discount = 0.03 (FinalTotal = 399.98).
        // Previously assigned 0.02 net cost to the 0.01 line (double purchase price).
        var ids2 = Enumerable.Range(1, 5).Select(i => Guid.Parse($"00000000-0000-0000-0000-00000000000{i}")).ToArray();
        var lines2 = new List<(Guid LineId, decimal LineTotal)>
        {
            (ids2[0], 100m), (ids2[1], 100m), (ids2[2], 100m), (ids2[3], 100m),
            (ids2[4], 0.01m)
        };
        var res2 = InventoryCosting.ProratePurchaseInvoiceNetCosts(lines2, 400.01m, 0.03m, 399.98m);
        Assert.Equal(399.98m, res2.Values.Sum());
        Assert.Equal(0.01m, res2[ids2[4]]);
        foreach (var (lineId, lineTotal) in lines2)
        {
            Assert.InRange(res2[lineId], 0m, lineTotal);
        }
    }

    [Fact]
    public void ZeroCostInventory_SupportsFullV1LifecycleAcrossBlendingSalesReturnsAdjustmentsStocktakesAndPostings()
    {
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var date = DateOnly.FromDateTime(BaseUtc.UtcDateTime);

        // 1. Free receipt into empty stock (10 units @ 0.00 -> Qty 10, Val 0.00, MWAC 0.00)
        var balance = StockBalance.Create(warehouseId, productId, variantId, BaseUtc);
        var freeReceipt = balance.ApplyIncreaseWithValue(10m, 0.00m, BaseUtc);
        Assert.Equal(10m, freeReceipt.BalanceAfter);
        Assert.Equal(0.00m, freeReceipt.ValueBalanceAfter);
        Assert.Equal(0.000000m, freeReceipt.UnitCostSnapshot);
        Assert.Equal(0.00m, balance.CurrentUnitCost);

        // 3. Paid receipt into zero-cost stock (10 units @ 1,000.00 -> Qty 20, Val 1,000.00, MWAC 50.00)
        var paidIntoZero = balance.ApplyIncreaseWithValue(10m, 1000.00m, BaseUtc);
        Assert.Equal(20m, paidIntoZero.BalanceAfter);
        Assert.Equal(1000.00m, paidIntoZero.ValueBalanceAfter);
        Assert.Equal(50.00m, balance.CurrentUnitCost);

        // 5. Sale of blended stock (4 units @ MWAC 50.00 -> COGS 200.00, Qty 16, Val 800.00, MWAC 50.00)
        var blendedSale = balance.ApplyDecreaseAtCurrentMwac(4m, BaseUtc);
        Assert.Equal(16m, blendedSale.BalanceAfter);
        Assert.Equal(800.00m, blendedSale.ValueBalanceAfter);
        Assert.Equal(200.00m, blendedSale.TotalCost);
        Assert.Equal(50.00m, balance.CurrentUnitCost);

        // 2. Free receipt into positive-cost stock (4 units @ 0.00 -> Qty 20, Val 800.00, MWAC 40.00)
        var freeIntoPaid = balance.ApplyIncreaseWithValue(4m, 0.00m, BaseUtc);
        Assert.Equal(20m, freeIntoPaid.BalanceAfter);
        Assert.Equal(800.00m, freeIntoPaid.ValueBalanceAfter);
        Assert.Equal(40.00m, balance.CurrentUnitCost);

        // Reduce blended pool to zero quantity cleanly
        var exhaustBlended = balance.ApplyDecreaseAtCurrentMwac(20m, BaseUtc);
        Assert.Equal(0m, exhaustBlended.BalanceAfter);
        Assert.Equal(0.00m, exhaustBlended.ValueBalanceAfter);
        Assert.Equal(800.00m, exhaustBlended.TotalCost);
        Assert.Null(balance.CurrentUnitCost);

        // 12. Positive-cost receipt after reaching zero -> Qty 5, Val 500.00, MWAC 100.00
        var reopen = balance.ApplyIncreaseWithValue(5m, 500.00m, BaseUtc);
        Assert.Equal(5m, reopen.BalanceAfter);
        Assert.Equal(500.00m, reopen.ValueBalanceAfter);
        Assert.Equal(100.00m, balance.CurrentUnitCost);

        // Standalone zero-cost pool for scenarios 4, 6, 7, 8, 9, 10, 11
        var z = StockBalance.Create(warehouseId, productId, variantId, BaseUtc, initialQuantity: 10m, initialValue: 0.00m);

        // 6. Purchase return of zero-cost goods (3 units @ exact 0.00 -> Qty 7, Val 0.00, MWAC 0.00)
        var zPurRet = z.ApplyDecreaseWithExactValue(3m, 0.00m, BaseUtc);
        Assert.Equal(7m, zPurRet.BalanceAfter);
        Assert.Equal(0.00m, zPurRet.TotalCost);
        Assert.Equal(0.00m, zPurRet.ValueBalanceAfter);
        Assert.Equal(0.00m, z.CurrentUnitCost);

        // 4. Sale of zero-cost stock (2 units -> COGS 0.00, Qty 5, Val 0.00, MWAC 0.00)
        var zSale = z.ApplyDecreaseAtCurrentMwac(2m, BaseUtc);
        Assert.Equal(5m, zSale.BalanceAfter);
        Assert.Equal(0.00m, zSale.TotalCost);
        Assert.Equal(0.00m, zSale.ValueBalanceAfter);
        Assert.Equal(0.00m, z.CurrentUnitCost);

        // 7. Sales return into zero-cost stock (zero orig COGS -> Qty 6, Val 0.00, MWAC 0.00)
        var revZero = InventoryCosting.ComputeSalesReturnReversedCogs(0.00m, 2m, 0m, 0m, 1m);
        Assert.Equal(0.00m, revZero);
        var zSaleRet = z.ApplyIncreaseWithValue(1m, revZero, BaseUtc);
        Assert.Equal(6m, zSaleRet.BalanceAfter);
        Assert.Equal(0.00m, zSaleRet.ValueBalanceAfter);
        Assert.Equal(0.00m, z.CurrentUnitCost);

        // 8. Manual issue of zero-cost stock (1 unit -> Qty 5, Val 0.00) + skips JE
        var zAdj = z.ApplyDecreaseAtCurrentMwac(1m, BaseUtc);
        Assert.Equal(5m, zAdj.BalanceAfter);
        Assert.Equal(0.00m, zAdj.TotalCost);
        var zAdjMov = StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-Z", StockMovementDirection.Decrease,
            1m, zAdj.BalanceAfter, "Damaged free stock", BaseUtc, "admin-1", cost: zAdj, adjustmentCategory: AdjustmentCategory.WriteOff);
        Assert.Null(InventoryPostingBuilder.BuildManualAdjustmentRequest(zAdjMov, BaseUtc, "admin-1"));

        // 9. Stocktake surplus (+2) on zero-cost stock -> Qty 7, Val 0.00, MWAC 0.00, JE skipped
        var zSurplus = z.ApplyIncreaseAtCurrentMwac(2m, BaseUtc);
        Assert.Equal(7m, zSurplus.BalanceAfter);
        Assert.Equal(0.00m, zSurplus.TotalCost);
        Assert.Equal(0.00m, zSurplus.ValueBalanceAfter);
        Assert.Equal(0.00m, z.CurrentUnitCost);

        // 10. Stocktake shortage (-2) on zero-cost stock -> Qty 5, Val 0.00, MWAC 0.00, JE skipped
        var zShortage = z.ApplyDecreaseAtCurrentMwac(2m, BaseUtc);
        Assert.Equal(5m, zShortage.BalanceAfter);
        Assert.Equal(0.00m, zShortage.TotalCost);
        Assert.Equal(0.00m, zShortage.ValueBalanceAfter);

        var stSessionId = Guid.NewGuid();
        var stSession = StocktakeSession.CreateDraft(stSessionId, warehouseId, "ST-ZERO", BaseUtc, "admin-1",
            [StocktakeLine.Create(stSessionId, productId, variantId, 5m)]);
        var stSurpMov = StockMovement.CreateStocktakeVariance(
            warehouseId, productId, variantId, "SKU-Z", StockMovementDirection.Increase, 2m, 7m, stSessionId, BaseUtc, "admin-1", cost: zSurplus);
        var stShortMov = StockMovement.CreateStocktakeVariance(
            warehouseId, productId, variantId, "SKU-Z", StockMovementDirection.Decrease, 2m, 5m, stSessionId, BaseUtc, "admin-1", cost: zShortage);
        Assert.Empty(InventoryPostingBuilder.BuildStocktakeRequests(stSession, [stSurpMov, stShortMov], BaseUtc, "admin-1"));

        // 11. Reduce zero-cost stock to zero quantity -> Qty 0, Val 0.00, MWAC null
        var zExhaust = z.ApplyDecreaseAtCurrentMwac(5m, BaseUtc);
        Assert.Equal(0m, zExhaust.BalanceAfter);
        Assert.Equal(0.00m, zExhaust.ValueBalanceAfter);
        Assert.Equal(0.00m, zExhaust.TotalCost);
        Assert.Null(z.CurrentUnitCost);

        // 13a. Zero-cost COGS skips InvoiceCogs JE; 100%-discounted purchase invoice posts balanced Stage 1 + Stage 2
        var sInvId = Guid.NewGuid();
        var sLine = SalesInvoiceLine.Create(sInvId, productId, variantId, "SKU-Z", "Free Shirt", 2m, 200m);
        sLine.RecordCogsAmount(0.00m);
        var sInv = SalesInvoice.CreateDraft(sInvId, "SINV-ZERO", null, SaleType.Cash, date, DiscountType.None, 0m, BaseUtc, "admin-1", [sLine]);
        Assert.Null(SalesPostingBuilder.BuildInvoiceCogsRequest(sInv, BaseUtc, "admin-1"));

        var pInvId = Guid.NewGuid();
        var pLine = PurchaseInvoiceLine.Create(pInvId, productId, variantId, "SKU-Z", 10m, 10m, 0m, 100m);
        var pInv = PurchaseInvoice.CreateDraft(pInvId, "PINV-FREE", Guid.NewGuid(), date, DiscountType.Percentage, 100m, BaseUtc, "admin-1", [pLine]);
        pInv.Approve(BaseUtc, "admin-1");
        var rec = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(pInv, BaseUtc, "admin-1")!;
        var alloc = PurchasingPostingBuilder.BuildImmediateDiscountAllocationRequest(pInv, Guid.NewGuid(), BaseUtc, "admin-1");
        Assert.Equal(rec.Lines.Sum(l => l.Debit), rec.Lines.Sum(l => l.Credit));
        Assert.Equal(alloc.Lines.Sum(l => l.Debit), alloc.Lines.Sum(l => l.Credit));
        Assert.DoesNotContain(rec.Lines, l => l.MappingKey == AccountingMappingKeys.AccountsPayable);
        Assert.Equal(0m, rec.Lines.Concat(alloc.Lines).Where(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts).Sum(l => l.Debit - l.Credit));
        Assert.Equal(0m, rec.Lines.Concat(alloc.Lines).Where(l => l.MappingKey == AccountingMappingKeys.Inventory).Sum(l => l.Debit - l.Credit));

        // 13b. NULL cost / unavailable original cost protections remain intact
        var nullCostMov = StockMovement.CreateManualAdjustment(
            warehouseId, productId, variantId, "SKU-NULL", StockMovementDirection.Decrease, 1m, 0m, "Missing cost", BaseUtc, "admin-1", cost: null);
        Assert.Throws<InvalidInventoryCostStateException>(() =>
            InventoryPostingBuilder.BuildManualAdjustmentRequest(nullCostMov, BaseUtc, "admin-1"));
        Assert.Throws<OriginalCostUnavailableException>(() =>
            InventoryCosting.ComputeSalesReturnReversedCogs(null, 2m, 0m, 0m, 1m));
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
    public void ComputeBaseQuantity_BlocksPositiveQuantityRoundingToZero()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QuantityValidation.ComputeBaseQuantity(0.001m, 0.1m));
        Assert.Equal(24.000m, QuantityValidation.ComputeBaseQuantity(2m, 12m));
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
        public Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(Guid variantId, CancellationToken cancellationToken, Guid? warehouseId = null) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(StockMovementSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(int pageNumber, int pageSize, CancellationToken cancellationToken, Guid? warehouseId = null) => throw new NotImplementedException();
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
        public Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(string? includeUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> CreateWarehouseAsync(CreateWarehouseInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> UpdateWarehouseAsync(UpdateWarehouseInput input, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SetWarehouseActiveAsync(Guid warehouseId, bool isActive, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> SetDefaultWarehouseAsync(Guid warehouseId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(StockTransferStatus? status, Guid? warehouseId, int pageNumber, int pageSize, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(Guid transferId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult<Guid>> CreateStockTransferDraftAsync(CreateStockTransferInput input, string createdByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> ExecuteStockTransferPostingAsync(Guid transferId, string postedByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<InventoryResult> CancelStockTransferAsync(Guid transferId, string cancelledByUserId, DateTimeOffset operationTimestampUtc, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
