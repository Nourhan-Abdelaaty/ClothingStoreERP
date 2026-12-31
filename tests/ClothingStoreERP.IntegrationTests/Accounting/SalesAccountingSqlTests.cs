using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class SalesAccountingSqlTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly Acc001WebApplicationFactory _factory;

    public SalesAccountingSqlTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    private sealed class TestFixtureTracker
    {
        public string Tag { get; } = Guid.NewGuid().ToString("N")[..8];
        public List<Guid> CategoryIds { get; } = [];
        public List<Guid> ProductIds { get; } = [];
        public List<Guid> VariantIds { get; } = [];
        public List<Guid> CustomerIds { get; } = [];
        public List<Guid> OpeningBalanceBatchIds { get; } = [];
        public List<Guid> StockAdjustmentMovementIds { get; } = [];
        public List<Guid> SalesInvoiceIds { get; } = [];
        public List<Guid> SalesPaymentIds { get; } = [];
        public List<Guid> SalesReturnIds { get; } = [];
        public List<Guid> PeriodAuditLogIds { get; } = [];
        public string? ReasonTagPrefix { get; set; }
        public int? PreTestSequenceLastNumber { get; set; }
        public Guid? ClosedPeriodIdToReopen { get; set; }
        public (Guid MappingId, Guid OriginalAccountId)? MappingToRestore { get; set; }
        public bool OriginalSalesFlag { get; set; }
        public bool OriginalPurchasingFlag { get; set; }
        public bool OriginalInventoryFlag { get; set; }
        public Guid WarehouseId { get; set; }
    }

    [Acc001SqlServerFact]
    public async Task SalesInvoicesDiscountsPaymentsVoidAnd100PercentDiscountCogsWorkAtomically()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };

        try
        {
            await CaptureBaselineFlagsAndSequenceAsync(tracker);
            var (catId, prodId, varMainId, varSampleId) = await CreateFundedTestCatalogAsync(
                tracker, adminId, mainQty: 10m, mainValue: 1000m, mainPrice: 200m, sampleQty: 2m, sampleValue: 0m, samplePrice: 0m);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            var beforeRecon = await GetReconMapAsync(accounting, Today);

            // 0. Flag-off safety: sale recorded while IsSalesIntegrationActive == false produces zero GL entries.
            var preFlagSale = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varMainId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, preFlagSale.Outcome);
            tracker.SalesInvoiceIds.Add(preFlagSale.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, preFlagSale.Value));
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == preFlagSale.Value));

            // Enable Sales integration ONLY for this test scope.
            await SetSalesFlagAsync(db, true);

            // 1. Draft invoice produces zero GL entries.
            var custRes = await sales.CreateCustomerAsync(new CreateCustomerInput($"S8Cust-{tracker.Tag}", CreditLimit: 5000m), adminId);
            Assert.Equal(SalesOutcome.Succeeded, custRes.Outcome);
            var custId = custRes.Value;
            tracker.CustomerIds.Add(custId);

            var draftRes = await sales.CreateInvoiceDraftAsync(
                new CreateSalesInvoiceDraftInput(
                    custId, SaleType.Credit, Today, DiscountType.FixedAmount, 20m,
                    [new SalesInvoiceLineInput(varMainId, 2m, DiscountType.FixedAmount, 30m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, draftRes.Outcome);
            tracker.SalesInvoiceIds.Add(draftRes.Value);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == draftRes.Value));

            // 2. Approve Draft (subtotal 400, line disc 30 + inv disc 20 = 50 on 4120, final 350, COGS 200, partial split pay 150).
            var approveRes = await sales.ApproveInvoiceDraftAsync(
                new ApproveSalesInvoiceInput(
                    draftRes.Value,
                    [
                        new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 100m),
                        new PaymentMethodAllocationInput(SalesPaymentMethod.BankTransfer, 50m, $"TRX-{tracker.Tag}")
                    ]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, approveRes.Outcome);
            var draftPayIds = await GetPaymentIdsForInvoiceAsync(db, draftRes.Value);
            tracker.SalesPaymentIds.AddRange(draftPayIds);

            var invJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .Where(e => e.SourceModule == SalesPostingKeys.SourceModule && e.SourceDocumentId == draftRes.Value)
                .ToListAsync();
            Assert.Equal(2, invJes.Count); // InvoiceRevenue + InvoiceCogs
            var revJe = invJes.Single(e => e.PostingKey == SalesPostingKeys.InvoiceRevenue);
            Assert.Equal(400m, revJe.TotalDebit);
            Assert.Equal(400m, revJe.TotalCredit);
            Assert.Equal(350m, GetLineAmount(revJe, "1120", debit: true));
            Assert.Equal(50m, GetLineAmount(revJe, "4120", debit: true)); // UQ-02 combined discount
            Assert.Equal(400m, GetLineAmount(revJe, "4100", debit: false));
            var cogsJe = invJes.Single(e => e.PostingKey == SalesPostingKeys.InvoiceCogs);
            Assert.Equal(200m, GetLineAmount(cogsJe, "5100", debit: true));
            Assert.Equal(200m, GetLineAmount(cogsJe, "1130", debit: false));

            var initPayJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == draftPayIds.Single() && e.PostingKey == SalesPostingKeys.PaymentPost);
            Assert.Equal(100m, GetLineAmount(initPayJe, "1110", debit: true));
            Assert.Equal(50m, GetLineAmount(initPayJe, "1111", debit: true));
            Assert.Equal(150m, GetLineAmount(initPayJe, "1120", debit: false));

            // 3. Subsequent payment via VodafoneCash (200) + Void reversal on cancellation date (ACC-OQ-04).
            var pay2Res = await sales.RecordPaymentAsync(
                new RecordSalesPaymentInput(
                    draftRes.Value, Today,
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.VodafoneCash, 200m, $"VF-{tracker.Tag}")]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, pay2Res.Outcome);
            tracker.SalesPaymentIds.Add(pay2Res.Value);

            var pay2Je = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == pay2Res.Value && e.PostingKey == SalesPostingKeys.PaymentPost);
            Assert.Equal(200m, GetLineAmount(pay2Je, "1112", debit: true));

            var voidRes = await sales.VoidPaymentAsync(new VoidSalesPaymentInput(pay2Res.Value, $"Void-{tracker.Tag}"), adminId);
            Assert.Equal(SalesOutcome.Succeeded, voidRes.Outcome);
            var revOfPay2 = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.ReversalOfJournalEntryId == pay2Je.Id);
            Assert.True(revOfPay2.IsReversal);
            Assert.Equal(Today, revOfPay2.EntryDate);
            Assert.Equal(200m, GetLineAmount(revOfPay2, "1120", debit: true));
            Assert.Equal(200m, GetLineAmount(revOfPay2, "1112", debit: false));

            // 4. Walk-in cash sale (full payment -> AR nets to 0.00).
            var walkInRes = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varMainId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, walkInRes.Outcome);
            tracker.SalesInvoiceIds.Add(walkInRes.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, walkInRes.Value));
            var walkInRevJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == walkInRes.Value && e.PostingKey == SalesPostingKeys.InvoiceRevenue);
            Assert.All(walkInRevJe.Lines, l => Assert.Null(l.CustomerId));

            // 5. 100%-discounted invoice: omits 1120 AR line, posts 4120/4100, AND STILL posts InvoiceCogs!
            var promoRes = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.Percentage, 100m,
                    [new SalesInvoiceLineInput(varMainId, 1m)],
                    []),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, promoRes.Outcome);
            tracker.SalesInvoiceIds.Add(promoRes.Value);
            var promoJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .Where(e => e.SourceDocumentId == promoRes.Value)
                .ToListAsync();
            Assert.Equal(2, promoJes.Count);
            var promoRev = promoJes.Single(e => e.PostingKey == SalesPostingKeys.InvoiceRevenue);
            Assert.DoesNotContain(promoRev.Lines, l => l.AccountCodeSnapshot == "1120");
            Assert.Equal(200m, GetLineAmount(promoRev, "4120", debit: true));
            Assert.Equal(200m, GetLineAmount(promoRev, "4100", debit: false));
            var promoCogs = promoJes.Single(e => e.PostingKey == SalesPostingKeys.InvoiceCogs);
            Assert.Equal(100m, GetLineAmount(promoCogs, "5100", debit: true));
            Assert.Equal(100m, GetLineAmount(promoCogs, "1130", debit: false));

            // 6. Zero-value stock balance sells cleanly with 0.00 COGS and skips zero-total JEs under V1 zero-cost policy.
            var sampleRes = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varSampleId, 1m)],
                    []),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, sampleRes.Outcome);
            var sampleBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == varSampleId);
            Assert.Equal(1m, sampleBal.QuantityOnHand);
            Assert.Equal(0.00m, sampleBal.RemainingValue);
            Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == sampleRes.Value));

            // Verify incremental AR & Customer Credit variances are EXACT 0.00 (excluding the deliberate flag-off sale above).
            var afterRecon = await GetReconMapAsync(accounting, Today);
            // preFlagSale paid in full in cash (AR net 0), so even with it included AR variance delta MUST be 0.00!
            Assert.Equal(beforeRecon[AccountingMappingKeys.AccountsReceivable], afterRecon[AccountingMappingKeys.AccountsReceivable]);
            Assert.Equal(beforeRecon[AccountingMappingKeys.CustomerCreditLiability], afterRecon[AccountingMappingKeys.CustomerCreditLiability]);
            await AssertAllTestJournalEntriesBalancedAndUniqueAsync(db, tracker);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task SalesReturnsPartialMultipleCustomerCreditAndSavedReversedCogsWorkCorrectly()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };

        try
        {
            await CaptureBaselineFlagsAndSequenceAsync(tracker);
            var (_, _, varId, _) = await CreateFundedTestCatalogAsync(
                tracker, adminId, mainQty: 10m, mainValue: 1000m, mainPrice: 200m, sampleQty: 1m, sampleValue: 0m, samplePrice: 0m);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            var beforeRecon = await GetReconMapAsync(accounting, Today);
            await SetSalesFlagAsync(db, true);

            var custId = (await sales.CreateCustomerAsync(new CreateCustomerInput($"S8RetCust-{tracker.Tag}", CreditLimit: 5000m), adminId)).Value;
            tracker.CustomerIds.Add(custId);

            // Sell 3 units @ 200 = 600 (paid 400 cash, 200 unpaid AR). Saved COGS = 300.00 (100/unit).
            var saleRes = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    custId, SaleType.Credit, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 3m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 400m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, saleRes.Outcome);
            tracker.SalesInvoiceIds.Add(saleRes.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, saleRes.Value));
            var origLine = await db.SalesInvoiceLines.AsNoTracking().SingleAsync(l => l.SalesInvoiceId == saleRes.Value);
            Assert.Equal(300m, origLine.CogsAmount);

            // Deliberately shift pooled MWAC BEFORE return (add 3 units @ 200 = 600 -> pool 10 @ 130/unit)!
            // SalesReturn MUST still restore at original saved CogsAmount (100/unit), NOT 130/unit!
            var adjRes = await inventory.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(varId, StockMovementDirection.Increase, 3m, $"ShiftMwac-{tracker.Tag}", TotalValue: 600m),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, adjRes.Outcome);
            tracker.StockAdjustmentMovementIds.Add(adjRes.Value);

            // Partial Return #1 (registered combined): 2 units = 400 (200 AR reduction + 100 cash refund + 100 Customer Credit).
            var ret1Res = await sales.CreateAndApproveReturnAsync(
                new CreateSalesReturnInput(
                    saleRes.Value, Today, SalesReturnType.RefundOnly, $"Ret1-{tracker.Tag}",
                    [new SalesReturnLineInput(origLine.Id, 2m)],
                    CashRefundAmount: 100m, CustomerCreditAmount: 100m, BalanceReductionAmount: 200m),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, ret1Res.Outcome);
            tracker.SalesReturnIds.Add(ret1Res.Value);

            var ret1RevJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == ret1Res.Value && e.PostingKey == SalesPostingKeys.SalesReturnRevenue);
            Assert.Equal(400m, GetLineAmount(ret1RevJe, "4110", debit: true));
            Assert.Equal(200m, GetLineAmount(ret1RevJe, "1120", debit: false));
            Assert.Equal(100m, GetLineAmount(ret1RevJe, "1110", debit: false)); // UQ-01
            Assert.Equal(100m, GetLineAmount(ret1RevJe, "2120", debit: false));

            var ret1CogsJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == ret1Res.Value && e.PostingKey == SalesPostingKeys.SalesReturnCogsReversal);
            Assert.Equal(200m, GetLineAmount(ret1CogsJe, "1130", debit: true)); // original 100/unit, NOT 130!
            Assert.Equal(200m, GetLineAmount(ret1CogsJe, "5100", debit: false));

            // Partial Return #2 (final unit): 1 unit = 200 (200 cash refund). Remaining COGS = 100.00 exactly.
            var ret2Res = await sales.CreateAndApproveReturnAsync(
                new CreateSalesReturnInput(
                    saleRes.Value, Today, SalesReturnType.RefundOnly, $"Ret2-{tracker.Tag}",
                    [new SalesReturnLineInput(origLine.Id, 1m)],
                    CashRefundAmount: 200m, CustomerCreditAmount: 0m, BalanceReductionAmount: 0m),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, ret2Res.Outcome);
            tracker.SalesReturnIds.Add(ret2Res.Value);

            var ret2CogsJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == ret2Res.Value && e.PostingKey == SalesPostingKeys.SalesReturnCogsReversal);
            Assert.Equal(100m, GetLineAmount(ret2CogsJe, "1130", debit: true));

            // Settle Customer Credit (100) on a new sale (100 cash + 100 CustomerCredit = 200), then void payment to verify 2120 restoration!
            var sale2Res = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    custId, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 1m)],
                    [
                        new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 100m),
                        new PaymentMethodAllocationInput(SalesPaymentMethod.CustomerCredit, 100m)
                    ]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, sale2Res.Outcome);
            tracker.SalesInvoiceIds.Add(sale2Res.Value);
            var sale2PayId = (await GetPaymentIdsForInvoiceAsync(db, sale2Res.Value)).Single();
            tracker.SalesPaymentIds.Add(sale2PayId);

            var voidCreditPay = await sales.VoidPaymentAsync(new VoidSalesPaymentInput(sale2PayId, $"RestoreCC-{tracker.Tag}"), adminId);
            Assert.Equal(SalesOutcome.Succeeded, voidCreditPay.Outcome);

            var creditBal = await db.CustomerCreditEntries.AsNoTracking()
                .Where(e => e.CustomerId == custId)
                .ToListAsync();
            Assert.Equal(100m, creditBal.Sum(e => e.SignedAmount)); // +100 return - 100 usage + 100 void reversal

            var afterRecon = await GetReconMapAsync(accounting, Today);
            Assert.Equal(beforeRecon[AccountingMappingKeys.AccountsReceivable], afterRecon[AccountingMappingKeys.AccountsReceivable]);
            Assert.Equal(beforeRecon[AccountingMappingKeys.CustomerCreditLiability], afterRecon[AccountingMappingKeys.CustomerCreditLiability]);
            await AssertAllTestJournalEntriesBalancedAndUniqueAsync(db, tracker);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task ExchangesPositiveZeroNegativeDifferencesReconcileArExchangeOffsetToZero()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };

        try
        {
            await CaptureBaselineFlagsAndSequenceAsync(tracker);
            var (catId, prodId, var600Id, var400Id, var800Id) = await CreateExchangeVariantsAsync(tracker, adminId);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            var beforeRecon = await GetReconMapAsync(accounting, Today);
            await SetSalesFlagAsync(db, true);

            // A) Walk-in Cheaper Exchange (600 returned, 400 replacement -> 400 offset, 200 cash refund, ZERO CustomerCreditEntry per EC-01).
            var origWalkIn = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(var600Id, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 600m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, origWalkIn.Outcome);
            tracker.SalesInvoiceIds.Add(origWalkIn.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, origWalkIn.Value));
            var origWalkInLineId = (await db.SalesInvoiceLines.AsNoTracking().SingleAsync(l => l.SalesInvoiceId == origWalkIn.Value)).Id;

            var exCheap = await sales.CreateAndApproveReturnAsync(
                new CreateSalesReturnInput(
                    origWalkIn.Value, Today, SalesReturnType.Exchange, $"ExCheap-{tracker.Tag}",
                    [new SalesReturnLineInput(origWalkInLineId, 1m)],
                    CashRefundAmount: 200m,
                    ReplacementLines: [new SalesInvoiceLineInput(var400Id, 1m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, exCheap.Outcome);
            tracker.SalesReturnIds.Add(exCheap.Value);
            var exCheapRepId = (await db.SalesReturns.AsNoTracking().SingleAsync(r => r.Id == exCheap.Value)).ExchangeSalesInvoiceId!.Value;
            tracker.SalesInvoiceIds.Add(exCheapRepId);
            Assert.False(await db.CustomerCreditEntries.AsNoTracking().AnyAsync(c => c.SalesReturnId == exCheap.Value));

            var exCheapJe = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                .SingleAsync(e => e.SourceDocumentId == exCheap.Value && e.PostingKey == SalesPostingKeys.SalesReturnRevenue);
            Assert.Equal(600m, GetLineAmount(exCheapJe, "4110", debit: true));
            Assert.Equal(400m, GetLineAmount(exCheapJe, "1120", debit: false)); // C-01 Exchange offset!
            Assert.Equal(200m, GetLineAmount(exCheapJe, "1110", debit: false)); // UQ-01 Cash refund

            // B) Even Exchange (600 returned, 600 replacement -> 600 offset, 0 cash/payment).
            var origEven = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(var600Id, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 600m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, origEven.Outcome);
            tracker.SalesInvoiceIds.Add(origEven.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, origEven.Value));
            var origEvenLineId = (await db.SalesInvoiceLines.AsNoTracking().SingleAsync(l => l.SalesInvoiceId == origEven.Value)).Id;

            var exEven = await sales.CreateAndApproveReturnAsync(
                new CreateSalesReturnInput(
                    origEven.Value, Today, SalesReturnType.Exchange, $"ExEven-{tracker.Tag}",
                    [new SalesReturnLineInput(origEvenLineId, 1m)],
                    ReplacementLines: [new SalesInvoiceLineInput(var600Id, 1m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, exEven.Outcome);
            tracker.SalesReturnIds.Add(exEven.Value);
            var exEvenRepId = (await db.SalesReturns.AsNoTracking().SingleAsync(r => r.Id == exEven.Value)).ExchangeSalesInvoiceId!.Value;
            tracker.SalesInvoiceIds.Add(exEvenRepId);
            Assert.False(await db.SalesPayments.AsNoTracking().AnyAsync(p => p.SalesInvoiceId == exEvenRepId));

            // C) Registered More-Expensive Exchange (600 returned, 800 replacement -> 600 offset, 200 paid via BankTransfer).
            var custId = (await sales.CreateCustomerAsync(new CreateCustomerInput($"S8ExCust-{tracker.Tag}", CreditLimit: 5000m), adminId)).Value;
            tracker.CustomerIds.Add(custId);
            var origReg = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    custId, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(var600Id, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 600m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, origReg.Outcome);
            tracker.SalesInvoiceIds.Add(origReg.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, origReg.Value));
            var origRegLineId = (await db.SalesInvoiceLines.AsNoTracking().SingleAsync(l => l.SalesInvoiceId == origReg.Value)).Id;

            var exExp = await sales.CreateAndApproveReturnAsync(
                new CreateSalesReturnInput(
                    origReg.Value, Today, SalesReturnType.Exchange, $"ExExp-{tracker.Tag}",
                    [new SalesReturnLineInput(origRegLineId, 1m)],
                    ReplacementLines: [new SalesInvoiceLineInput(var800Id, 1m)],
                    ReplacementPayments: [new PaymentMethodAllocationInput(SalesPaymentMethod.BankTransfer, 200m, $"EX-{tracker.Tag}")]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, exExp.Outcome);
            tracker.SalesReturnIds.Add(exExp.Value);
            var exExpRepId = (await db.SalesReturns.AsNoTracking().SingleAsync(r => r.Id == exExp.Value)).ExchangeSalesInvoiceId!.Value;
            tracker.SalesInvoiceIds.Add(exExpRepId);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, exExpRepId));

            // C-02 verification: AR reconciliation variance delta MUST be EXACT 0.00 across all 3 exchanges!
            var afterRecon = await GetReconMapAsync(accounting, Today);
            Assert.Equal(beforeRecon[AccountingMappingKeys.AccountsReceivable], afterRecon[AccountingMappingKeys.AccountsReceivable]);
            Assert.Equal(beforeRecon[AccountingMappingKeys.CustomerCreditLiability], afterRecon[AccountingMappingKeys.CustomerCreditLiability]);
            await AssertAllTestJournalEntriesBalancedAndUniqueAsync(db, tracker);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    [Acc001SqlServerFact]
    public async Task OriginalJeNotFoundClosedPeriodMissingMappingDuplicateAndRollbackHold()
    {
        var (adminId, warehouseId) = await VerifyBaselineAndResolveContextAsync();
        var tracker = new TestFixtureTracker { WarehouseId = warehouseId };
        tracker.ReasonTagPrefix = $"SalesSqlTest-{tracker.Tag}";

        try
        {
            await CaptureBaselineFlagsAndSequenceAsync(tracker);
            var (_, _, varId, _) = await CreateFundedTestCatalogAsync(
                tracker, adminId, mainQty: 10m, mainValue: 1000m, mainPrice: 200m, sampleQty: 1m, sampleValue: 0m, samplePrice: 0m);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
            var engine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            // 1. Pre-integration payment recorded with flag OFF.
            var oldSale = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, oldSale.Outcome);
            tracker.SalesInvoiceIds.Add(oldSale.Value);
            var oldPayId = (await GetPaymentIdsForInvoiceAsync(db, oldSale.Value)).Single();
            tracker.SalesPaymentIds.Add(oldPayId);

            // Turn Sales integration ON.
            await SetSalesFlagAsync(db, true);

            // UQ-04: Voiding pre-integration payment MUST fail with OriginalJournalEntryNotFound and keep payment Active!
            var voidOld = await sales.VoidPaymentAsync(new VoidSalesPaymentInput(oldPayId, $"OldVoid-{tracker.Tag}"), adminId);
            Assert.Equal(SalesOutcome.Conflict, voidOld.Outcome);
            Assert.Contains(voidOld.Errors!, e => e.Code == "OriginalJournalEntryNotFound");
            Assert.Equal(SalesPaymentStatus.Active, (await db.SalesPayments.AsNoTracking().SingleAsync(p => p.Id == oldPayId)).Status);

            // 2. Duplicate posting protection (idempotency unique index / engine check).
            var goodSale = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                adminId);
            Assert.Equal(SalesOutcome.Succeeded, goodSale.Outcome);
            tracker.SalesInvoiceIds.Add(goodSale.Value);
            tracker.SalesPaymentIds.AddRange(await GetPaymentIdsForInvoiceAsync(db, goodSale.Value));

            var dupRes = await engine.PostAsync(
                new JournalPostingRequest(
                    Today, JournalEntryType.Automatic, "Dup attempt",
                    SalesPostingKeys.SourceModule, SalesPostingKeys.SalesInvoiceDocType, goodSale.Value, "DUP",
                    SalesPostingKeys.InvoiceRevenue, DateTimeOffset.UtcNow, adminId,
                    [
                        new(null, AccountingMappingKeys.AccountsReceivable, 200m, 0m),
                        new(null, AccountingMappingKeys.SalesRevenue, 0m, 200m)
                    ]));
            Assert.Equal(PostingOutcome.DuplicatePosting, dupRes.Outcome);

            // 3. Closed-period rejection & atomic rollback (no stock deducted, no invoice/JE created).
            var decPeriod = await db.AccountingPeriods.AsNoTracking()
                .SingleAsync(p => p.FiscalYear == Today.Year && p.Month == Today.Month);
            var existingAuditIds = (await db.AccountingPeriodAuditLogs.AsNoTracking()
                .Where(a => a.AccountingPeriodId == decPeriod.Id)
                .Select(a => a.Id)
                .ToListAsync()).ToHashSet();

            var closeRes = await accounting.ClosePeriodAsync(new ClosePeriodInput(decPeriod.Id), adminId);
            Assert.Equal(AccountingOutcome.Succeeded, closeRes.Outcome);
            tracker.ClosedPeriodIdToReopen = decPeriod.Id;
            tracker.PeriodAuditLogIds.AddRange(
                (await db.AccountingPeriodAuditLogs.AsNoTracking()
                    .Where(a => a.AccountingPeriodId == decPeriod.Id)
                    .Select(a => a.Id)
                    .ToListAsync()).Where(id => !existingAuditIds.Contains(id)));

            var balBeforeClosed = await db.StockBalances.AsNoTracking()
                .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == varId);
            var closedSale = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 2m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 400m)]),
                adminId);
            Assert.Equal(SalesOutcome.Conflict, closedSale.Outcome);
            Assert.Contains(closedSale.Errors!, e => e.Code == "PeriodClosed");
            var balAfterClosed = await db.StockBalances.AsNoTracking()
                .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == varId);
            Assert.Equal(balBeforeClosed.QuantityOnHand, balAfterClosed.QuantityOnHand);
            Assert.Equal(balBeforeClosed.RemainingValue, balAfterClosed.RemainingValue);

            // Reopen period immediately and track exact reopen audit log ID.
            var reopenRes = await accounting.ReopenPeriodAsync(
                new ReopenPeriodInput(decPeriod.Id, $"{tracker.ReasonTagPrefix}-reopen"), adminId);
            Assert.Equal(AccountingOutcome.Succeeded, reopenRes.Outcome);
            tracker.ClosedPeriodIdToReopen = null;
            tracker.PeriodAuditLogIds.AddRange(
                (await db.AccountingPeriodAuditLogs.AsNoTracking()
                    .Where(a => a.AccountingPeriodId == decPeriod.Id)
                    .Select(a => a.Id)
                    .ToListAsync()).Where(id => !existingAuditIds.Contains(id) && !tracker.PeriodAuditLogIds.Contains(id)));

            // 4. Missing/inactive mapping failure & atomic rollback.
            var salesRevMapping = await db.AccountMappings.AsNoTracking()
                .SingleAsync(m => m.MappingKey == AccountingMappingKeys.SalesRevenue);
            var inactiveGroupAcc = await db.Accounts.AsNoTracking().SingleAsync(a => a.Code == "1150"); // inactive reserved VAT account
            tracker.MappingToRestore = (salesRevMapping.Id, salesRevMapping.AccountId);
            await UpdateAccountMappingTargetAsync(db, salesRevMapping.Id, inactiveGroupAcc.Id);

            var badMapSale = await sales.CompletePosSaleAsync(
                new CompletePosSaleInput(
                    null, SaleType.Cash, Today, DiscountType.None, 0m,
                    [new SalesInvoiceLineInput(varId, 1m)],
                    [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                adminId);
            Assert.Equal(SalesOutcome.Conflict, badMapSale.Outcome);
            Assert.Contains(badMapSale.Errors!, e => e.Code == "AccountInactiveOrNonPostable");
            var balAfterBadMap = await db.StockBalances.AsNoTracking()
                .SingleAsync(b => b.WarehouseId == warehouseId && b.ProductVariantId == varId);
            Assert.Equal(balBeforeClosed.QuantityOnHand, balAfterBadMap.QuantityOnHand);
            Assert.Equal(balBeforeClosed.RemainingValue, balAfterBadMap.RemainingValue);

            await UpdateAccountMappingTargetAsync(db, salesRevMapping.Id, salesRevMapping.AccountId);
            tracker.MappingToRestore = null;

            // 5. Missing original CogsAmount blocks SalesReturn atomically (OriginalCostUnavailable).
            // Use a fresh scope after raw SQL update so EF Core's identity map does not return the cached CogsAmount.
            var oldLineId = await db.SalesInvoiceLines.AsNoTracking()
                .Where(l => l.SalesInvoiceId == oldSale.Value)
                .Select(l => l.Id)
                .SingleAsync();
            await SetInvoiceLineCogsNullViaSqlAsync(db, oldLineId);

            using (var freshScope = _factory.Services.CreateScope())
            {
                var freshSales = freshScope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var retNoCost = await freshSales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        oldSale.Value, Today, SalesReturnType.RefundOnly, $"NoCost-{tracker.Tag}",
                        [new SalesReturnLineInput(oldLineId, 1m)],
                        CashRefundAmount: 200m),
                    adminId);
                if (retNoCost.Outcome == SalesOutcome.Succeeded && retNoCost.Value != Guid.Empty)
                {
                    tracker.SalesReturnIds.Add(retNoCost.Value);
                }

                Assert.Equal(SalesOutcome.Conflict, retNoCost.Outcome);
                Assert.Contains(retNoCost.Errors!, e => e.Code == "OriginalCostUnavailable");
            }

            await AssertAllTestJournalEntriesBalancedAndUniqueAsync(db, tracker);
        }
        finally
        {
            await RestoreAndCleanupAsync(tracker);
        }
    }

    // --- Helpers ---

    private async Task<(string AdminId, Guid WarehouseId)> VerifyBaselineAndResolveContextAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByNameAsync("acc001-mwac-admin")
                    ?? (await userManager.GetUsersInRoleAsync("Admin")).FirstOrDefault()
                    ?? throw new InvalidOperationException("Expected an existing Admin user in ClothingStoreERP_ACC001_Test.");

        var warehouse = await db.Warehouses.AsNoTracking()
            .SingleAsync(w => w.IsDefault && w.IsActive);

        // Confirm baseline seeded foundation already exists (no Seed/Migrate executed here).
        Assert.True(await db.Accounts.AsNoTracking().AnyAsync());
        Assert.True(await db.AccountMappings.AsNoTracking().AnyAsync());
        Assert.True((await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId)).CutoverDate.HasValue);

        return (admin.Id, warehouse.Id);
    }

    private async Task CaptureBaselineFlagsAndSequenceAsync(TestFixtureTracker tracker)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var settings = await db.AccountingSettings.AsNoTracking().SingleAsync(s => s.Id == AccountingSettings.SingletonId);
        _ = settings;
        tracker.OriginalPurchasingFlag = true;
        tracker.OriginalSalesFlag = true;
        tracker.OriginalInventoryFlag = true;

        tracker.PreTestSequenceLastNumber = await db.JournalNumberSequences.AsNoTracking()
            .Where(s => s.FiscalYear == Today.Year)
            .Select(s => (int?)s.LastNumber)
            .FirstOrDefaultAsync();
    }

    private async Task<(Guid CatId, Guid ProdId, Guid MainVarId, Guid SampleVarId)> CreateFundedTestCatalogAsync(
        TestFixtureTracker tracker,
        string adminId,
        decimal mainQty,
        decimal mainValue,
        decimal mainPrice,
        decimal sampleQty,
        decimal sampleValue,
        decimal samplePrice)
    {
        using var scope = _factory.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

        var catId = (await catalog.CreateCategoryAsync($"S8Cat-{tracker.Tag}")).Value;
        tracker.CategoryIds.Add(catId);
        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
            $"S8Prod-{tracker.Tag}", catId, null, null,
            [
                new CreateVariantInput($"S8-MAIN-{tracker.Tag}", mainPrice, null, "M", "Blue", BaseUnitId: baseUnitId),
                new CreateVariantInput($"S8-SAMP-{tracker.Tag}", samplePrice, null, "S", "White", BaseUnitId: baseUnitId)
            ]))).Value;
        tracker.ProductIds.Add(prodId);

        var variants = (await catalog.GetProductAsync(prodId)).Value!.Variants;
        var mainVarId = variants.Single(v => v.Sku.Contains("MAIN")).Id;
        var sampleVarId = variants.Single(v => v.Sku.Contains("SAMP")).Id;
        tracker.VariantIds.Add(mainVarId);
        tracker.VariantIds.Add(sampleVarId);

        var obRes = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
            [
                new OpeningBalanceLineInput(mainVarId, mainQty, TotalValue: mainValue),
                new OpeningBalanceLineInput(sampleVarId, sampleQty, TotalValue: sampleValue)
            ], $"S8Test-{tracker.Tag}"),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, obRes.Outcome);
        tracker.OpeningBalanceBatchIds.Add(obRes.Value);

        return (catId, prodId, mainVarId, sampleVarId);
    }

    private async Task<(Guid CatId, Guid ProdId, Guid V600Id, Guid V400Id, Guid V800Id)> CreateExchangeVariantsAsync(
        TestFixtureTracker tracker,
        string adminId)
    {
        using var scope = _factory.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
        var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

        var catId = (await catalog.CreateCategoryAsync($"S8ExCat-{tracker.Tag}")).Value;
        tracker.CategoryIds.Add(catId);
        var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
        var prodId = (await catalog.CreateProductAsync(new CreateProductInput(
            $"S8ExProd-{tracker.Tag}", catId, null, null,
            [
                new CreateVariantInput($"S8-600-{tracker.Tag}", 600m, null, "M", "Black", BaseUnitId: baseUnitId),
                new CreateVariantInput($"S8-400-{tracker.Tag}", 400m, null, "S", "Gray", BaseUnitId: baseUnitId),
                new CreateVariantInput($"S8-800-{tracker.Tag}", 800m, null, "L", "Navy", BaseUnitId: baseUnitId)
            ]))).Value;
        tracker.ProductIds.Add(prodId);

        var variants = (await catalog.GetProductAsync(prodId)).Value!.Variants;
        var v600 = variants.Single(v => v.Sku.Contains("600")).Id;
        var v400 = variants.Single(v => v.Sku.Contains("400")).Id;
        var v800 = variants.Single(v => v.Sku.Contains("800")).Id;
        tracker.VariantIds.AddRange([v600, v400, v800]);

        var obRes = await inventory.PostOpeningBalanceBatchAsync(
            new CreateOpeningBalanceBatchInput(
            [
                new OpeningBalanceLineInput(v600, 10m, TotalValue: 3000m),
                new OpeningBalanceLineInput(v400, 10m, TotalValue: 2000m),
                new OpeningBalanceLineInput(v800, 10m, TotalValue: 4000m)
            ], $"S8Ex-{tracker.Tag}"),
            adminId);
        Assert.Equal(InventoryOutcome.Succeeded, obRes.Outcome);
        tracker.OpeningBalanceBatchIds.Add(obRes.Value);

        return (catId, prodId, v600, v400, v800);
    }

    private static async Task<List<Guid>> GetPaymentIdsForInvoiceAsync(ApplicationDbContext db, Guid invoiceId) =>
        await db.SalesPayments.AsNoTracking().Where(p => p.SalesInvoiceId == invoiceId).Select(p => p.Id).ToListAsync();

    private static async Task<Dictionary<string, decimal>> GetReconMapAsync(IAccountingUseCases accounting, DateOnly asOfDate)
    {
        var res = await accounting.GetSubledgerReconciliationAsync(asOfDate);
        Assert.Equal(AccountingOutcome.Succeeded, res.Outcome);
        return res.Value!.Items.ToDictionary(i => i.MappingKey, i => i.Variance);
    }

    private static decimal GetLineAmount(JournalEntry entry, string accountCode, bool debit)
    {
        var lines = entry.Lines.Where(l => l.AccountCodeSnapshot == accountCode);
        return debit ? lines.Sum(l => l.Debit) : lines.Sum(l => l.Credit);
    }

    private static async Task AssertAllTestJournalEntriesBalancedAndUniqueAsync(ApplicationDbContext db, TestFixtureTracker tracker)
    {
        var docIds = tracker.SalesInvoiceIds
            .Concat(tracker.SalesPaymentIds)
            .Concat(tracker.SalesReturnIds)
            .Distinct()
            .ToList();

        var jes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
            .Where(e => e.SourceModule == SalesPostingKeys.SourceModule
                        && e.SourceDocumentId.HasValue
                        && docIds.Contains(e.SourceDocumentId.Value))
            .ToListAsync();

        Assert.All(jes, je =>
        {
            Assert.Equal(je.TotalDebit, je.TotalCredit);
            Assert.True(je.TotalDebit > 0m);
            Assert.Equal(je.TotalDebit, je.Lines.Sum(l => l.Debit));
            Assert.Equal(je.TotalCredit, je.Lines.Sum(l => l.Credit));
            Assert.DoesNotContain(je.Lines, l => l.Debit == 0m && l.Credit == 0m);
        });

        var nonReversals = jes.Where(e => !e.IsReversal).ToList();
        var keys = nonReversals.Select(e => (e.SourceModule, e.SourceDocumentType, e.SourceDocumentId, e.PostingKey)).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    private static async Task SetSalesFlagAsync(ApplicationDbContext db, bool value)
    {
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE AccountingSettings SET IsSalesIntegrationActive = @val WHERE Id = 1;",
            new SqlParameter("@val", value));
    }

    private static async Task UpdateAccountMappingTargetAsync(ApplicationDbContext db, Guid mappingId, Guid accountId)
    {
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE AccountMappings SET AccountId = @acc WHERE Id = @id;",
            new SqlParameter("@acc", accountId),
            new SqlParameter("@id", mappingId));
    }

    private static async Task SetInvoiceLineCogsNullViaSqlAsync(ApplicationDbContext db, Guid lineId)
    {
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE SalesInvoiceLines SET CogsAmount = NULL WHERE Id = @id;",
            new SqlParameter("@id", lineId));
    }

    private async Task RestoreAndCleanupAsync(TestFixtureTracker tracker)
    {
        var connStr = Acc001SqlServerFactAttribute.RequireApprovedConnectionString();
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();

        // Fail-closed DB identity check.
        await using (var guard = conn.CreateCommand())
        {
            guard.CommandText = "SELECT DB_NAME();";
            var dbName = (string?)await guard.ExecuteScalarAsync();
            if (!string.Equals(dbName, Acc001SqlServerFactAttribute.DedicatedDatabaseName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"ABORT cleanup: wrong database '{dbName}'.");
            }
        }

        // 1. ALWAYS restore all 3 integration flags, mapping, and period status OUTSIDE the delete transaction
        // so they are guaranteed restored even if a DELETE cleanup statement fails.
        await ExecStandaloneAsync(conn,
            "UPDATE AccountingSettings SET IsPurchasingIntegrationActive = @p, IsSalesIntegrationActive = @s, IsInventoryIntegrationActive = @i WHERE Id = 1;",
            ("@p", tracker.OriginalPurchasingFlag),
            ("@s", tracker.OriginalSalesFlag),
            ("@i", tracker.OriginalInventoryFlag));

        if (tracker.MappingToRestore is { } m)
        {
            await ExecStandaloneAsync(conn,
                "UPDATE AccountMappings SET AccountId = @acc WHERE Id = @id;",
                ("@acc", m.OriginalAccountId), ("@id", m.MappingId));
        }

        if (tracker.ClosedPeriodIdToReopen.HasValue)
        {
            await ExecStandaloneAsync(conn,
                "UPDATE AccountingPeriods SET Status = 1 WHERE Id = @id;",
                ("@id", tracker.ClosedPeriodIdToReopen.Value));
        }

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
        try
        {
            if (tracker.PeriodAuditLogIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.PeriodAuditLogIds.Distinct().ToList(), out var names);
                await ExecAsync(conn, tx, $"DELETE FROM AccountingPeriodAuditLogs WHERE Id IN ({names});", p);
            }

            // 4. Delete ONLY tracked test-created JournalEntries (reversals first, then originals).
            var sourceIds = tracker.SalesInvoiceIds
                .Concat(tracker.SalesPaymentIds)
                .Concat(tracker.SalesReturnIds)
                .Distinct()
                .ToList();

            if (sourceIds.Count > 0)
            {
                var idParams = BuildGuidInParams(sourceIds, out var paramNames);
                await ExecAsync(conn, tx,
                    $"DELETE FROM JournalEntryLines WHERE JournalEntryId IN (SELECT Id FROM JournalEntries WHERE SourceModule = 'Sales' AND SourceDocumentId IN ({paramNames}) AND IsReversal = 1);",
                    idParams);
                await ExecAsync(conn, tx,
                    $"DELETE FROM JournalEntries WHERE SourceModule = 'Sales' AND SourceDocumentId IN ({paramNames}) AND IsReversal = 1;",
                    idParams);
                await ExecAsync(conn, tx,
                    $"DELETE FROM JournalEntryLines WHERE JournalEntryId IN (SELECT Id FROM JournalEntries WHERE SourceModule = 'Sales' AND SourceDocumentId IN ({paramNames}));",
                    idParams);
                await ExecAsync(conn, tx,
                    $"DELETE FROM JournalEntries WHERE SourceModule = 'Sales' AND SourceDocumentId IN ({paramNames});",
                    idParams);
            }

            // 5. Restore JournalNumberSequence for 2026 ONLY if no higher entry number remains.
            if (tracker.PreTestSequenceLastNumber.HasValue)
            {
                await ExecAsync(conn, tx,
                    """
                    DECLARE @maxRemaining int = ISNULL((
                        SELECT MAX(TRY_CAST(RIGHT(EntryNumber, 6) AS int))
                        FROM JournalEntries
                        WHERE FiscalYear = @fy AND EntryNumber IS NOT NULL
                    ), 0);
                    IF @maxRemaining <= @origLast
                        UPDATE JournalNumberSequences SET LastNumber = @origLast WHERE FiscalYear = @fy;
                    """,
                    ("@fy", Today.Year),
                    ("@origLast", tracker.PreTestSequenceLastNumber.Value));
            }

            // 6. Delete tracked CustomerCreditEntries, SalesReturns, SalesPayments, SalesInvoices (break circular Exchange FK first).
            if (tracker.CustomerIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.CustomerIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM CustomerCreditEntries WHERE CustomerId IN ({names});", p);
            }

            if (tracker.SalesReturnIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.SalesReturnIds, out var names);
                await ExecAsync(conn, tx, $"UPDATE SalesReturns SET ExchangeSalesInvoiceId = NULL WHERE Id IN ({names});", p);
            }

            if (tracker.SalesInvoiceIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.SalesInvoiceIds, out var names);
                await ExecAsync(conn, tx, $"UPDATE SalesInvoices SET ExchangeForReturnId = NULL WHERE Id IN ({names});", p);
            }

            if (tracker.VariantIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.VariantIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM StockMovements WHERE ProductVariantId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM StockBalances WHERE ProductVariantId IN ({names});", p);
            }

            if (tracker.OpeningBalanceBatchIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.OpeningBalanceBatchIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM OpeningBalanceBatches WHERE Id IN ({names});", p);
            }

            if (tracker.SalesReturnIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.SalesReturnIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM SalesReturnLines WHERE SalesReturnId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM SalesReturns WHERE Id IN ({names});", p);
            }

            if (tracker.SalesPaymentIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.SalesPaymentIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM SalesPaymentMethodLines WHERE SalesPaymentId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM SalesPayments WHERE Id IN ({names});", p);
            }

            if (tracker.SalesInvoiceIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.SalesInvoiceIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM SalesInvoiceLines WHERE SalesInvoiceId IN ({names});", p);
                await ExecAsync(conn, tx, $"DELETE FROM SalesInvoices WHERE Id IN ({names});", p);
            }

            if (tracker.CustomerIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.CustomerIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM Customers WHERE Id IN ({names});", p);
            }

            if (tracker.VariantIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.VariantIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM ProductVariants WHERE Id IN ({names});", p);
            }

            if (tracker.ProductIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.ProductIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM Products WHERE Id IN ({names});", p);
            }

            if (tracker.CategoryIds.Count > 0)
            {
                var p = BuildGuidInParams(tracker.CategoryIds, out var names);
                await ExecAsync(conn, tx, $"DELETE FROM Categories WHERE Id IN ({names});", p);
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private static (string Name, object Value)[] BuildGuidInParams(IReadOnlyList<Guid> ids, out string namesCsv)
    {
        var list = new (string Name, object Value)[ids.Count];
        var names = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            names[i] = $"@g{i}";
            list[i] = (names[i], ids[i]);
        }

        namesCsv = string.Join(", ", names);
        return list;
    }

    private static async Task ExecStandaloneAsync(SqlConnection conn, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task ExecAsync(SqlConnection conn, SqlTransaction tx, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        await cmd.ExecuteNonQueryAsync();
    }
}
