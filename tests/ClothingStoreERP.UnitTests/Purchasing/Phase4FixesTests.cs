using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Purchasing;
using ClothingStoreERP.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class Phase4FixesTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 23);
    private const string AdminUserId = "admin-user-001";

    private sealed class UnusedPostingEngine : IAccountingPostingEngine
    {
        public Task<PostingResult> PostAsync(JournalPostingRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");

        public Task<PostingResult> ReverseAsync(JournalReversalRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");

        public Task<AccountingResult<Guid>> ResolveAccountIdAsync(string mappingKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");
    }

    private static ApplicationDbContext CreateUnusedDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=UnitOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    // --- P4-F01: Purchase discount remainder allocation with zero-price bonus lines ---

    [Fact]
    public void ProratePurchaseInvoiceNetCosts_BonusLineSortingLast_AllocatesRemainderToLastPositiveLine()
    {
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var bonusId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

        var allocated = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            [(id1, 100m), (id2, 100m), (id3, 100m), (bonusId, 0m)],
            invoiceSubtotal: 300m,
            invoiceDiscountAmount: 10m,
            invoiceFinalTotal: 290m);

        Assert.Equal(96.67m, allocated[id1]);
        Assert.Equal(96.67m, allocated[id2]);
        Assert.Equal(96.66m, allocated[id3]);
        Assert.Equal(0.00m, allocated[bonusId]);
        Assert.All(allocated.Values, value => Assert.True(value >= 0m));
        Assert.Equal(290.00m, allocated.Values.Sum());
    }

    [Fact]
    public void ApplyPerLineDiscountProration_PartialReturnsThenZeroPriceBonusLineLast_FullyReconcilesDiscount()
    {
        var invoiceId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var line1Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var line2Id = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var line3Id = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var bonusLineId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

        PurchaseReturn CreateSingleLineReturn(Guid invLineId, decimal price, string sku)
        {
            var retId = Guid.NewGuid();
            var line = PurchaseReturnLine.Create(retId, invLineId, productId, Guid.NewGuid(), sku, 1m, price);
            return PurchaseReturn.CreateDraft(
                retId,
                PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp),
                invoiceId,
                supplierId,
                BaseDate,
                "Defect",
                BaseTimestamp,
                AdminUserId,
                [line]);
        }

        var receivedDiscounts = new Dictionary<Guid, decimal>
        {
            [line1Id] = 3.33m,
            [line2Id] = 3.33m,
            [line3Id] = 3.34m,
            [bonusLineId] = 0.00m
        };
        var acceptedQty = new Dictionary<Guid, decimal>
        {
            [line1Id] = 1m,
            [line2Id] = 1m,
            [line3Id] = 1m,
            [bonusLineId] = 1m
        };
        var emptyDict = new Dictionary<Guid, decimal>();

        var ret1 = CreateSingleLineReturn(line1Id, 100m, "SKU-1");
        ret1.ApplyPerLineDiscountProration(receivedDiscounts, acceptedQty, emptyDict, emptyDict);
        Assert.Equal(3.33m, ret1.TotalProratedDiscountAmount);
        Assert.Equal(96.67m, ret1.TotalReturnAmount);

        var ret2 = CreateSingleLineReturn(line2Id, 100m, "SKU-2");
        ret2.ApplyPerLineDiscountProration(receivedDiscounts, acceptedQty, new Dictionary<Guid, decimal> { [line1Id] = 1m }, new Dictionary<Guid, decimal> { [line1Id] = 3.33m });
        Assert.Equal(3.33m, ret2.TotalProratedDiscountAmount);
        Assert.Equal(96.67m, ret2.TotalReturnAmount);

        var ret3 = CreateSingleLineReturn(line3Id, 100m, "SKU-3");
        ret3.ApplyPerLineDiscountProration(receivedDiscounts, acceptedQty, new Dictionary<Guid, decimal> { [line1Id] = 1m, [line2Id] = 1m }, new Dictionary<Guid, decimal> { [line1Id] = 3.33m, [line2Id] = 3.33m });
        Assert.Equal(3.34m, ret3.TotalProratedDiscountAmount);
        Assert.Equal(96.66m, ret3.TotalReturnAmount);

        // Return zero-price bonus line last: zero discount share and zero net return amount.
        var retBonus = CreateSingleLineReturn(bonusLineId, 0m, "SKU-BONUS");
        retBonus.ApplyPerLineDiscountProration(
            receivedDiscounts,
            acceptedQty,
            new Dictionary<Guid, decimal> { [line1Id] = 1m, [line2Id] = 1m, [line3Id] = 1m },
            new Dictionary<Guid, decimal> { [line1Id] = 3.33m, [line2Id] = 3.33m, [line3Id] = 3.34m });
        Assert.Equal(0.00m, retBonus.TotalProratedDiscountAmount);
        Assert.Equal(0.00m, retBonus.TotalReturnAmount);

        Assert.Equal(10.00m, ret1.TotalProratedDiscountAmount + ret2.TotalProratedDiscountAmount + ret3.TotalProratedDiscountAmount + retBonus.TotalProratedDiscountAmount);
        Assert.Equal(290.00m, ret1.TotalReturnAmount + ret2.TotalReturnAmount + ret3.TotalReturnAmount + retBonus.TotalReturnAmount);
    }

    [Fact]
    public void ApplyPerLineDiscountProration_FullReturnWithZeroPriceBonusLineSortingLast_ReconcilesDiscount()
    {
        var retId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var line1Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var line2Id = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var line3Id = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var bonusLineId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

        var lines = new[]
        {
            PurchaseReturnLine.Create(retId, line1Id, productId, Guid.NewGuid(), "SKU-1", 1m, 100m),
            PurchaseReturnLine.Create(retId, line2Id, productId, Guid.NewGuid(), "SKU-2", 1m, 100m),
            PurchaseReturnLine.Create(retId, line3Id, productId, Guid.NewGuid(), "SKU-3", 1m, 100m),
            PurchaseReturnLine.Create(retId, bonusLineId, productId, Guid.NewGuid(), "SKU-BONUS", 1m, 0m)
        };

        var fullReturn = PurchaseReturn.CreateDraft(
            retId,
            PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp),
            invoiceId,
            supplierId,
            BaseDate,
            "Full return",
            BaseTimestamp,
            AdminUserId,
            lines);

        fullReturn.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal>
            {
                [line1Id] = 3.33m,
                [line2Id] = 3.33m,
                [line3Id] = 3.34m,
                [bonusLineId] = 0.00m
            },
            new Dictionary<Guid, decimal>
            {
                [line1Id] = 1m,
                [line2Id] = 1m,
                [line3Id] = 1m,
                [bonusLineId] = 1m
            },
            new Dictionary<Guid, decimal>(),
            new Dictionary<Guid, decimal>());

        Assert.Equal(3.33m, fullReturn.Lines.Single(l => l.PurchaseInvoiceLineId == line1Id).ProratedDiscountAmount);
        Assert.Equal(3.33m, fullReturn.Lines.Single(l => l.PurchaseInvoiceLineId == line2Id).ProratedDiscountAmount);
        Assert.Equal(3.34m, fullReturn.Lines.Single(l => l.PurchaseInvoiceLineId == line3Id).ProratedDiscountAmount);
        Assert.Equal(0.00m, fullReturn.Lines.Single(l => l.PurchaseInvoiceLineId == bonusLineId).ProratedDiscountAmount);
        Assert.Equal(0.00m, fullReturn.Lines.Single(l => l.PurchaseInvoiceLineId == bonusLineId).ReturnAmount);
        Assert.Equal(10.00m, fullReturn.TotalProratedDiscountAmount);
        Assert.Equal(290.00m, fullReturn.TotalReturnAmount);
    }

    [Theory]
    [InlineData(1.00, 99.66)]
    [InlineData(2.00, 99.33)]
    public void ApplyPerLineDiscountProration_ResidualLineReturnedAlone_MatchesReceivedNetCostExactly(
        decimal invoiceDiscount,
        decimal expectedV3NetReturn)
    {
        var invoiceId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var line1Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var line2Id = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var line3Id = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var variant3Id = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();

        var acceptedLines = new List<(Guid LineId, decimal LineTotal)>
        {
            (line1Id, 100m),
            (line2Id, 100m),
            (line3Id, 100m)
        };
        var finalTotal = 300m - invoiceDiscount;
        var netCosts = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            acceptedLines,
            invoiceSubtotal: 300m,
            invoiceDiscountAmount: invoiceDiscount,
            invoiceFinalTotal: finalTotal);

        var receivedDiscounts = acceptedLines.ToDictionary(
            l => l.LineId,
            l => MoneyValidation.Round2(l.LineTotal - netCosts[l.LineId]));
        var acceptedQty = acceptedLines.ToDictionary(l => l.LineId, _ => 1m);

        var balanceV3 = StockBalance.Create(warehouseId, productId, variant3Id, BaseTimestamp);
        balanceV3.ApplyIncreaseWithValue(1m, netCosts[line3Id], BaseTimestamp);

        var retV3Id = Guid.NewGuid();
        var retV3 = PurchaseReturn.CreateDraft(
            retV3Id,
            PurchaseReturn.GenerateReturnNumber(retV3Id, BaseTimestamp),
            invoiceId,
            supplierId,
            BaseDate,
            "Return V3 alone",
            BaseTimestamp,
            AdminUserId,
            [PurchaseReturnLine.Create(retV3Id, line3Id, productId, variant3Id, "SKU-3", 1m, 100m)]);

        retV3.ApplyPerLineDiscountProration(
            receivedDiscounts,
            acceptedQty,
            new Dictionary<Guid, decimal>(),
            new Dictionary<Guid, decimal>());

        Assert.Equal(expectedV3NetReturn, retV3.TotalReturnAmount);

        var decreaseResult = balanceV3.ApplyDecreaseWithExactValue(1m, retV3.TotalReturnAmount, BaseTimestamp);
        Assert.Equal(0m, decreaseResult.BalanceAfter);
        Assert.Equal(0m, decreaseResult.ValueBalanceAfter);
    }

    [Fact]
    public void ProratePurchaseInvoiceNetCosts_AllZeroAndHundredPercentDiscount_RemainValid()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();

        var allZero = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            [(id1, 0m), (id2, 0m)],
            invoiceSubtotal: 0m,
            invoiceDiscountAmount: 0m,
            invoiceFinalTotal: 0m);
        Assert.Equal(0m, allZero[id1]);
        Assert.Equal(0m, allZero[id2]);

        var bonusId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var paidId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var fullDiscount = InventoryCosting.ProratePurchaseInvoiceNetCosts(
            [(paidId, 300m), (bonusId, 0m)],
            invoiceSubtotal: 300m,
            invoiceDiscountAmount: 300m,
            invoiceFinalTotal: 0m);
        Assert.Equal(0m, fullDiscount[paidId]);
        Assert.Equal(0m, fullDiscount[bonusId]);
    }

    // --- P4-F02: Prevent Walk-in AR reopening after cash refund ---

    [Theory]
    [InlineData(1000, 1000, 0, true)]     // No prior cash refund -> allowed
    [InlineData(1000, 1000, 400, false)]  // Cash refund depends on payment -> rejected
    [InlineData(1000, 1000, 1000, false)] // Full cash refund -> rejected
    [InlineData(1000, 600, 400, true)]    // Second payment (400) still covers refund -> allowed
    [InlineData(1000, 601, 400, false)]   // Remaining (399) < refund (400) -> rejected
    [InlineData(1000, 500, 500, true)]    // Exact remaining (500) == refund (500) -> allowed
    public void CanVoidWalkInPayment_EnforcesRefundCoverageRules(
        decimal activePaidBeforeVoid,
        decimal paymentAmountToVoid,
        decimal approvedCashRefunded,
        bool expected)
    {
        var actual = SalesStore.CanVoidWalkInPayment(
            activePaidBeforeVoid,
            paymentAmountToVoid,
            approvedCashRefunded);

        Assert.Equal(expected, actual);
    }

    // --- P4-F04: Exception mapping safety ---

    [Fact]
    public void PurchasingMapDbUpdateException_ReturnsSafeFailureWithoutExposingDatabaseDetails()
    {
        using var db = CreateUnusedDbContext();
        var store = new PurchasingStore(db, new UnusedPostingEngine(), NullLogger<PurchasingStore>.Instance);
        var ex = new DbUpdateException(
            "SQL internal error on secret_table_xyz.",
            new InvalidOperationException("Sensitive constraint name IX_Secret_123."));

        var result = store.MapDbUpdateException("VoidSupplierPayment", ex);

        Assert.Equal(PurchasingOutcome.Failure, result.Outcome);
        var error = Assert.Single(result.Errors!);
        Assert.Equal("PurchasingPersistenceFailure", error.Code);
        Assert.DoesNotContain("secret_table_xyz", error.Message ?? string.Empty);
        Assert.DoesNotContain("IX_Secret_123", error.Message ?? string.Empty);
    }

    [Fact]
    public void SalesMapDbUpdateFailure_CancelInvoiceDraft_ReturnsConflictWithoutExposingDatabaseDetails()
    {
        using var db = CreateUnusedDbContext();
        var store = new SalesStore(db, new UnusedPostingEngine(), NullLogger<SalesStore>.Instance);
        var ex = new DbUpdateException(
            "SQL internal error on secret_sales_table.",
            new InvalidOperationException("Sensitive FK violation FK_Secret."));

        var result = store.MapDbUpdateFailure("CancelInvoiceDraft", ex);

        Assert.Equal(SalesOutcome.Conflict, result.Outcome);
        var error = Assert.Single(result.Errors!);
        Assert.Equal("ConcurrencyConflict", error.Code);
        Assert.DoesNotContain("secret_sales_table", error.Message ?? string.Empty);
        Assert.DoesNotContain("FK_Secret", error.Message ?? string.Empty);
    }
}
