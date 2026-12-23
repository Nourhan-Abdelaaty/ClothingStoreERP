using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Int001SqlTestCollection.Name)]
public sealed class CrossModuleAccountingIntegrationSqlTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly DateOnly CutoverDate = new(2026, 1, 1);
    private static readonly DateOnly BaseDate = new(2026, 6, 15);
    private static readonly DateTimeOffset BaseClockUtc = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Int001WebApplicationFactory _factory;

    public CrossModuleAccountingIntegrationSqlTests(Int001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Int001SqlServerFact]
    public async Task EndToEnd_Int001_AllThreeFlagsSimultaneously_ReconcilesAllModulesReportsAndDashboard()
    {
        _factory.Clock.SetUtcNow(BaseClockUtc);

        // Step 0: Provision fresh ClothingStoreERP_INT001_Test strictly via the explicit /seed HTTP POST workflow.
        var (adminId, warehouseId) = await ProvisionViaExplicitSeedWorkflowAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Int001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            // Confirm fresh baseline before activating flags inside this isolated test DB.
            var initialSettings = await db.AccountingSettings.AsNoTracking()
                .SingleAsync(s => s.Id == AccountingSettings.SingletonId);
            Assert.False(initialSettings.IsPurchasingIntegrationActive);
            Assert.False(initialSettings.IsSalesIntegrationActive);
            Assert.False(initialSettings.IsInventoryIntegrationActive);
            Assert.Equal(0, await db.JournalEntries.CountAsync());
        }

        // Set CutoverDate = 2026-01-01 and enable ALL THREE integration flags simultaneously inside try/finally.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

            var cutoverRes = await accounting.SetCutoverDateAsync(new SetCutoverDateInput(CutoverDate), adminId);
            Assert.Equal(AccountingOutcome.Succeeded, cutoverRes.Outcome);

            await SetAllIntegrationFlagsAsync(db, isActive: true);
        }

        try
        {
            var tag = Guid.NewGuid().ToString("N")[..6];

            // =========================================================================
            // INT-S01: Opening Balances & Cutover Ownership Guard (DEC-09-01)
            // =========================================================================
            Guid obVarId;
            Guid mainVarId;
            Guid altVarId;
            Guid zeroPriceVarId;
            Guid sampleVarId;
            Guid legacyUncostedVarId;
            Guid supAId;
            Guid supBId;
            Guid custAId;

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
                var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                var catId = (await catalog.CreateCategoryAsync($"INT-Cat-{tag}")).Value;
                obVarId = await CreateVariantAsync(catalog, catId, $"OB-{tag}", 150m);
                mainVarId = await CreateVariantAsync(catalog, catId, $"MAIN-{tag}", 200m);
                altVarId = await CreateVariantAsync(catalog, catId, $"ALT-{tag}", 120m);
                zeroPriceVarId = await CreateVariantAsync(catalog, catId, $"ZERO-{tag}", 0m);
                sampleVarId = await CreateVariantAsync(catalog, catId, $"SAMP-{tag}", 100m);
                legacyUncostedVarId = await CreateVariantAsync(catalog, catId, $"UNCOST-{tag}", 90m);

                supAId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"SupA-{tag}"), adminId)).Value;
                supBId = (await purchasing.CreateSupplierAsync(new CreateSupplierInput($"SupB-{tag}"), adminId)).Value;
                custAId = (await sales.CreateCustomerAsync(new CreateCustomerInput($"CustA-{tag}", CreditLimit: 50000m), adminId)).Value;

                // 1a. Pre-cutover operational inventory opening balance (2025-12-31 < 2026-01-01):
                //     10 units @ 80.00 = 800.00 (ZERO GL entry per DEC-09-01; cutover value owned by Accounting).
                _factory.Clock.SetUtcNow(new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero));
                var preOb = await inventory.PostOpeningBalanceBatchAsync(
                    new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(obVarId, 10m, TotalValue: 800m)]),
                    adminId);
                Assert.Equal(InventoryOutcome.Succeeded, preOb.Outcome);
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == preOb.Value));

                // 1b. Cutover day (2026-01-01): InventoryStore MUST reject with OpeningBalanceOwnedByAccounting.
                _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
                var atOb = await inventory.PostOpeningBalanceBatchAsync(
                    new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(mainVarId, 5m, TotalValue: 500m)]),
                    adminId);
                Assert.Equal(InventoryOutcome.Conflict, atOb.Outcome);
                Assert.Contains(atOb.Errors!, e => e.Code == "OpeningBalanceOwnedByAccounting");

                // 1c. Post-cutover (2026-06-15): InventoryStore MUST unconditionally reject.
                _factory.Clock.SetUtcNow(BaseClockUtc);
                var postOb = await inventory.PostOpeningBalanceBatchAsync(
                    new CreateOpeningBalanceBatchInput([new OpeningBalanceLineInput(mainVarId, 5m, TotalValue: 500m)]),
                    adminId);
                Assert.Equal(InventoryOutcome.Conflict, postOb.Outcome);
                Assert.Contains(postOb.Errors!, e => e.Code == "OpeningBalanceNotAllowedAfterCutover");

                // 1d. Accounting owns cutover GL Opening Balances:
                //     Dr Cash 10,000 | Dr Bank 20,000 | Dr VodafoneCash 5,000 | Dr Inventory 800 | Cr Equity(3900) 35,800
                var obGl = await accounting.PostOpeningBalancesAsync(
                    new PostOpeningBalancesInput(
                        CutoverDate,
                        "Cutover Opening Balances INT-001",
                        [
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 10000m, 0m),
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.BankTransfer, 20000m, 0m),
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.VodafoneCash, 5000m, 0m),
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.Inventory, 800m, 0m,
                                OpeningBalanceSubledgerType.Inventory, warehouseId),
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 35800m)
                        ]),
                    adminId);
                Assert.Equal(AccountingOutcome.Succeeded, obGl.Outcome);

                // 1e. Duplicate cutover opening balance MUST be rejected.
                var dupOb = await accounting.PostOpeningBalancesAsync(
                    new PostOpeningBalancesInput(
                        CutoverDate,
                        "Duplicate OB",
                        [
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.Inventory, 100m, 0m,
                                OpeningBalanceSubledgerType.Inventory, warehouseId),
                            new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                        ]),
                    adminId);
                Assert.Equal(AccountingOutcome.Conflict, dupOb.Outcome);

                await AssertAllSubledgersReconciledAsync(accounting, BaseDate, "INT-S01");
            }

            // =========================================================================
            // INT-S02: Purchase -> Inventory -> Accounting (incl. Discount, Initial Pay & G-03)
            // =========================================================================
            Guid pinvDiscountedId;
            Guid pinvDiscountedLineId;
            Guid pinv100DiscId;
            Guid pinvRejectedOnlyId;
            Guid initialSupPayId;

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // Draft invoice => ZERO GL entry.
                pinvDiscountedId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supAId, BaseDate,
                        [new PurchaseInvoiceLineInput(obVarId, 10m, 10m, 0m, 100m)],
                        DiscountType: DiscountType.FixedAmount,
                        DiscountValue: 100m,
                        InitialPaidAmount: 400m,
                        InitialPaymentMethod: PaymentMethod.BankTransfer,
                        InitialPaymentReferenceNumber: $"BNK-{tag}"),
                    adminId)).Value;
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == pinvDiscountedId));

                // Approve: Stage 1 Recognition (Dr 1130 1000 / Cr 2110 900 / Cr 5110 100)
                //        + Stage 2 Allocation (Dr 5110 100 / Cr 1130 100)
                //        + Initial Payment (Dr 2110 400 / Cr 1111 400)
                // MWAC pool for obVarId: 10*80 + 10*90 = 1700 / 20 = 85.00/unit.
                var appRes = await purchasing.ApprovePurchaseInvoiceAsync(pinvDiscountedId, adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, appRes.Outcome);

                var obBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == obVarId);
                Assert.Equal(20m, obBal.QuantityOnHand);
                Assert.Equal(1700m, obBal.RemainingValue);

                pinvDiscountedLineId = await db.PurchaseInvoiceLines.AsNoTracking()
                    .Where(l => l.PurchaseInvoiceId == pinvDiscountedId).Select(l => l.Id).SingleAsync();
                initialSupPayId = await db.SupplierPayments.AsNoTracking()
                    .Where(p => p.PurchaseInvoiceId == pinvDiscountedId).Select(p => p.Id).SingleAsync();

                // Second purchase to fund mainVarId (10 @ 100 = 1000) & altVarId (10 @ 50 = 500) & sampleVarId (2 @ 50 = 100)
                var fundInvId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supBId, BaseDate,
                        [
                            new PurchaseInvoiceLineInput(mainVarId, 10m, 10m, 0m, 100m),
                            new PurchaseInvoiceLineInput(altVarId, 10m, 10m, 0m, 50m),
                            new PurchaseInvoiceLineInput(sampleVarId, 2m, 2m, 0m, 50m)
                        ],
                        InitialPaidAmount: 1600m,
                        InitialPaymentMethod: PaymentMethod.Cash),
                    adminId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(fundInvId, adminId)).Outcome);

                // G-03a: 100%-discounted purchase invoice (Subtotal 200, Discount 200, FinalTotal 0.00).
                // Must omit AP line, post Recognition + Allocation cleanly, keep 5110 == 0.00, net Inventory == 0.00.
                pinv100DiscId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supAId, BaseDate,
                        [new PurchaseInvoiceLineInput(zeroPriceVarId, 2m, 2m, 0m, 100m)],
                        DiscountType: DiscountType.Percentage,
                        DiscountValue: 100m),
                    adminId)).Value;
                var app100 = await purchasing.ApprovePurchaseInvoiceAsync(pinv100DiscId, adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, app100.Outcome);

                var jes100 = await db.JournalEntries.Include(e => e.Lines).AsNoTracking()
                    .Where(e => e.SourceModule == PurchasingPostingKeys.SourceModule && e.SourceDocumentId == pinv100DiscId)
                    .ToListAsync();
                Assert.Equal(2, jes100.Count);
                Assert.Equal(0m, jes100.Single(e => e.PostingKey == PurchasingPostingKeys.InvoiceApproval)
                    .Lines.Sum(l => l.AccountCodeSnapshot == "2110" ? l.Credit : 0m));

                // G-03b: Rejected-only purchase invoice (Subtotal 0, Discount 0, FinalTotal 0).
                // Must approve cleanly and skip zero-total JE.
                pinvRejectedOnlyId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supAId, BaseDate,
                        [new PurchaseInvoiceLineInput(mainVarId, 3m, 0m, 3m, 100m, RejectionReason: "All damaged")]),
                    adminId)).Value;
                var appRej = await purchasing.ApprovePurchaseInvoiceAsync(pinvRejectedOnlyId, adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, appRej.Outcome);
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == pinvRejectedOnlyId));

                // 5110 clearing balance == 0.00; PurchaseDiscountReport == 100 + 200 = 300.00.
                Assert.Equal(0m, await GetGlBalanceByCodeAsync(db, "5110", BaseDate));
                var discRpt = (await accounting.GetPurchaseDiscountReportAsync(new PurchaseDiscountReportCriteria(CutoverDate, BaseDate))).Value!;
                Assert.Equal(300m, discRpt.NetDiscountsRecognized);

                await AssertAllSubledgersReconciledAsync(accounting, BaseDate, "INT-S02");
            }

            // =========================================================================
            // INT-S03: Sale -> Inventory -> Accounting (Credit, Walk-in, Split Pay, 100% Disc COGS)
            // =========================================================================
            Guid regSaleId;
            Guid regSaleLineObId;
            Guid walkInSaleId;
            Guid walkInSaleLineMainId;
            Guid freeSampleSaleId;
            Guid custSplitPayId;

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // 3a. Registered Credit sale: 4 units of obVarId @ 150 = 600 gross;
                //     line disc 40 + inv disc 60 = 100 combined on 4120; final 500;
                //     COGS = 4 * 85.00 = 340.00; remaining obVarId = 16 units, 1360.00 value.
                regSaleId = (await sales.CreateInvoiceDraftAsync(
                    new CreateSalesInvoiceDraftInput(
                        custAId, SaleType.Credit, BaseDate, DiscountType.FixedAmount, 60m,
                        [new SalesInvoiceLineInput(obVarId, 4m, DiscountType.FixedAmount, 40m)]),
                    adminId)).Value;
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == regSaleId));
                Assert.Equal(SalesOutcome.Succeeded, (await sales.ApproveInvoiceDraftAsync(
                    new ApproveSalesInvoiceInput(regSaleId, []), adminId)).Outcome);

                regSaleLineObId = await db.SalesInvoiceLines.AsNoTracking()
                    .Where(l => l.SalesInvoiceId == regSaleId).Select(l => l.Id).SingleAsync();

                // Record subsequent split payment: 100 Cash + 150 BankTransfer + 50 VodafoneCash = 300.00 (leaves 200 AR).
                var splitPayRes = await sales.RecordPaymentAsync(
                    new RecordSalesPaymentInput(
                        regSaleId, BaseDate,
                        [
                            new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 100m),
                            new PaymentMethodAllocationInput(SalesPaymentMethod.BankTransfer, 150m, $"SB-{tag}"),
                            new PaymentMethodAllocationInput(SalesPaymentMethod.VodafoneCash, 50m, $"SV-{tag}")
                        ]),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, splitPayRes.Outcome);
                custSplitPayId = splitPayRes.Value;

                // 3b. Walk-in Cash POS sale: 3 units of mainVarId @ 200 = 600 paid in Cash (COGS 3 * 100 = 300).
                var walkInRes = await sales.CompletePosSaleAsync(
                    new CompletePosSaleInput(
                        null, SaleType.Cash, BaseDate, DiscountType.None, 0m,
                        [new SalesInvoiceLineInput(mainVarId, 3m)],
                        [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 600m)]),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, walkInRes.Outcome);
                walkInSaleId = walkInRes.Value;
                walkInSaleLineMainId = await db.SalesInvoiceLines.AsNoTracking()
                    .Where(l => l.SalesInvoiceId == walkInSaleId).Select(l => l.Id).SingleAsync();

                // 3c. 100%-discounted sale: 2 units of sampleVarId @ 100 = 200 gross, 200 discount -> FinalTotal 0.00.
                //     Must STILL post InvoiceCogs (100.00) and clear sampleVarId RemainingValue to 0.00!
                var sampleRes = await sales.CompletePosSaleAsync(
                    new CompletePosSaleInput(
                        custAId, SaleType.Cash, BaseDate, DiscountType.Percentage, 100m,
                        [new SalesInvoiceLineInput(sampleVarId, 2m)],
                        []),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, sampleRes.Outcome);
                freeSampleSaleId = sampleRes.Value;

                var sampleBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == sampleVarId);
                Assert.Equal(0m, sampleBal.QuantityOnHand);
                Assert.Equal(0m, sampleBal.RemainingValue);

                var sampleJes = await db.JournalEntries.AsNoTracking()
                    .Where(e => e.SourceModule == SalesPostingKeys.SourceModule && e.SourceDocumentId == freeSampleSaleId)
                    .ToListAsync();
                Assert.Equal(2, sampleJes.Count);
                Assert.Contains(sampleJes, e => e.PostingKey == SalesPostingKeys.InvoiceCogs && e.TotalDebit == 100m);

                await AssertAllSubledgersReconciledAsync(accounting, BaseDate, "INT-S03");
            }

            // =========================================================================
            // INT-S04: Purchase Return -> Inventory -> Accounting (ACC-OQ-09, Credit, Refund, Settlement & G-02)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // 4a. Return 2 units from pinvDiscountedId (gross 200, prorated disc 20, net 180).
                //     Original net cost = 90/unit (NOT pooled MWAC 85.00!). Zero PPV.
                //     Remaining payable before return = 900 - 400 = 500 -> full 180 reduces AP (new remaining 320).
                //     obVarId: 16*85 - 180 = 1360 - 180 = 1180 / 14 = 84.285714.../unit.
                var pret1Id = (await purchasing.CreatePurchaseReturnDraftAsync(
                    new CreatePurchaseReturnInput(
                        pinvDiscountedId, BaseDate, "Partial return 1",
                        [new PurchaseReturnLineInput(pinvDiscountedLineId, 2m)]),
                    adminId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(pret1Id, adminId)).Outcome);

                var obBal = await db.StockBalances.AsNoTracking().SingleAsync(b => b.ProductVariantId == obVarId);
                Assert.Equal(14m, obBal.QuantityOnHand);
                Assert.Equal(1180m, obBal.RemainingValue);

                // 4b. Pay remaining 320 AP on pinvDiscountedId via Cash -> invoice remaining = 0.00.
                var payRest = await purchasing.RecordSupplierPaymentAsync(
                    new RecordSupplierPaymentInput(pinvDiscountedId, 320m, BaseDate, PaymentMethod.Cash), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, payRest.Outcome);

                // 4c. Return 5 more units from fully paid pinvDiscountedId (gross 500, prorated disc 50, net 450).
                //     Remaining payable == 0.00 => creates 450.00 SupplierCredit (1140); NO cash refund assumed!
                var pret2Id = (await purchasing.CreatePurchaseReturnDraftAsync(
                    new CreatePurchaseReturnInput(
                        pinvDiscountedId, BaseDate, "Overpaid return -> credit",
                        [new PurchaseReturnLineInput(pinvDiscountedLineId, 5m)]),
                    adminId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseReturnAsync(pret2Id, adminId)).Outcome);

                // 4d. Separate SupplierRefund: receive 150.00 VodafoneCash from SupA against 450.00 credit.
                var refundRes = await purchasing.RecordSupplierRefundAsync(
                    new RecordSupplierRefundInput(supAId, 150m, BaseDate, PaymentMethod.VodafoneCash, pret2Id, $"VF-{tag}"),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, refundRes.Outcome);

                // 4e. New invoice from SupA (300.00 unpaid) settled with remaining 300.00 SupplierCredit!
                var settleInvId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supAId, BaseDate,
                        [new PurchaseInvoiceLineInput(altVarId, 6m, 6m, 0m, 50m)]),
                    adminId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(settleInvId, adminId)).Outcome);

                var settleRes = await purchasing.SettleSupplierCreditAsync(
                    new SettleSupplierCreditInput(settleInvId, 300m, BaseDate, "Apply supplier credit"), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, settleRes.Outcome);

                // INT-BUG-01 verification: GetInvoiceAsync MUST reflect totalCreditSettled (300 - 300 = 0.00 remaining).
                var settledInv = (await purchasing.GetInvoiceAsync(settleInvId)).Value!;
                Assert.Equal(0m, settledInv.RemainingBalance);
                Assert.Equal(0m, settledInv.CreditDueInformational);

                // 5110 clearing balance == 0.00; PurchaseDiscountReport = 300 - 20 - 50 = 230.00.
                Assert.Equal(0m, await GetGlBalanceByCodeAsync(db, "5110", BaseDate));
                var discRpt = (await accounting.GetPurchaseDiscountReportAsync(new PurchaseDiscountReportCriteria(CutoverDate, BaseDate))).Value!;
                Assert.Equal(230m, discRpt.NetDiscountsRecognized);

                // G-02: Fail-closed test — temporarily turn off Purchasing flag to approve a pre-integration invoice,
                //       then turn flag back ON and verify ApprovePurchaseReturnAsync fails with OriginalJournalEntryNotFound!
                await SetPurchasingFlagAsync(db, false);
                var preIntInvId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                    new CreatePurchaseInvoiceInput(
                        supBId, BaseDate,
                        [new PurchaseInvoiceLineInput(altVarId, 2m, 2m, 0m, 50m)]),
                    adminId)).Value;
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.ApprovePurchaseInvoiceAsync(preIntInvId, adminId)).Outcome);
                var preIntLineId = await db.PurchaseInvoiceLines.AsNoTracking()
                    .Where(l => l.PurchaseInvoiceId == preIntInvId).Select(l => l.Id).SingleAsync();
                await SetPurchasingFlagAsync(db, true);

                var blockedRetId = (await purchasing.CreatePurchaseReturnDraftAsync(
                    new CreatePurchaseReturnInput(
                        preIntInvId, BaseDate, "Return against unposted invoice",
                        [new PurchaseReturnLineInput(preIntLineId, 1m)]),
                    adminId)).Value;
                var blockedRetRes = await purchasing.ApprovePurchaseReturnAsync(blockedRetId, adminId);
                Assert.Equal(PurchasingOutcome.Conflict, blockedRetRes.Outcome);
                Assert.Contains(blockedRetRes.Errors!, e => e.Code == "OriginalJournalEntryNotFound");
                Assert.Equal(PurchaseReturnStatus.Draft,
                    await db.PurchaseReturns.AsNoTracking().Where(r => r.Id == blockedRetId).Select(r => r.Status).SingleAsync());
                // Cancel the blocked draft return cleanly so Pending Actions stays clean.
                Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.CancelPurchaseReturnAsync(blockedRetId, adminId)).Outcome);

                // NOTE: preIntInvId was intentionally created flag-off strictly to verify G-02 fail-closed protection.
                // Verify incremental variance equals exact 100.00 (the unposted flag-off invoice) so we know zero OTHER drift exists.
                var reconG02 = (await accounting.GetSubledgerReconciliationAsync(BaseDate)).Value!;
                Assert.Equal(-100m, reconG02.Items.Single(i => i.MappingKey == AccountingMappingKeys.AccountsPayable).Variance);
                Assert.Equal(-100m, reconG02.Items.Single(i => i.MappingKey == AccountingMappingKeys.Inventory).Variance);
                Assert.Equal(0m, reconG02.Items.Single(i => i.MappingKey == AccountingMappingKeys.AccountsReceivable).Variance);
                Assert.Equal(0m, reconG02.Items.Single(i => i.MappingKey == AccountingMappingKeys.CustomerCreditLiability).Variance);
                Assert.Equal(0m, reconG02.Items.Single(i => i.MappingKey == AccountingMappingKeys.SupplierCreditReceivable).Variance);

                // Clean up G-02 variance effect by reversing/posting nothing — instead, post a manual Opening/Adjustment?
                // NO — do NOT fake GL entries. Track exact known G-02 pre-integration offset (-100 AP / -100 Inv) in helper!
            }

            const decimal expectedG02PreIntOffset = -100m;

            // =========================================================================
            // INT-S05: Sales Return -> Inventory -> Accounting (Saved ReversedCogs + Walk-in Cash-Only)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // 5a. Registered partial return on regSaleId: 2 of 4 units of obVarId.
                //     Net line price = (4*150 - 40 - 60) / 4 = 125.00/unit -> 2 units = 250.00.
                //     Original COGS = 340 for 4 units -> 2 units = 170.00 (NOT current shifted MWAC 84.29!).
                //     Unpaid AR on regSaleId is 200 -> BalanceReduction 200 + CustomerCredit 50 = 250.
                var sret1 = await sales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        regSaleId, BaseDate, SalesReturnType.RefundOnly, "Registered partial return",
                        [new SalesReturnLineInput(regSaleLineObId, 2m)],
                        CashRefundAmount: 0m,
                        CustomerCreditAmount: 50m,
                        BalanceReductionAmount: 200m),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, sret1.Outcome);

                var sret1Cogs = await db.SalesReturnLines.AsNoTracking()
                    .Where(l => l.SalesReturnId == sret1.Value).Select(l => l.ReversedCogsAmount).SingleAsync();
                Assert.Equal(170m, sret1Cogs);

                // 5b. Walk-in cash-only return: 1 unit of mainVarId (200.00 cash refund, zero CustomerCreditEntry).
                var walkRet = await sales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        walkInSaleId, BaseDate, SalesReturnType.RefundOnly, "Walk-in refund",
                        [new SalesReturnLineInput(walkInSaleLineMainId, 1m)],
                        CashRefundAmount: 200m,
                        CustomerCreditAmount: 0m,
                        BalanceReductionAmount: 0m),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, walkRet.Outcome);
                Assert.False(await db.CustomerCreditEntries.AsNoTracking().AnyAsync(c => c.SalesReturnId == walkRet.Value));

                await AssertAllSubledgersReconciledWithKnownG02OffsetAsync(accounting, BaseDate, expectedG02PreIntOffset, "INT-S05");
            }

            // =========================================================================
            // INT-S06: Exchanges (Cheaper Registered, More-Expensive with CustomerCredit)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // 6a. Cheaper exchange (Walk-in): return 1 mainVarId (200.00) for 1 altVarId (120.00), refund 80.00 Cash.
                var exCheap = await sales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        walkInSaleId, BaseDate, SalesReturnType.Exchange, "Walk-in cheaper exchange",
                        [new SalesReturnLineInput(walkInSaleLineMainId, 1m)],
                        CashRefundAmount: 80m,
                        ReplacementLines: [new SalesInvoiceLineInput(altVarId, 1m)]),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, exCheap.Outcome);

                // 6b. More-expensive exchange (Registered): return 1 remaining obVarId (125.00 net) for 1 mainVarId (200.00).
                //     ExchangeValueApplied = 125.00; DifferenceDue = 75.00 paid with 50.00 CustomerCredit + 25.00 Cash!
                var exExp = await sales.CreateAndApproveReturnAsync(
                    new CreateSalesReturnInput(
                        regSaleId, BaseDate, SalesReturnType.Exchange, "Registered upgrade exchange",
                        [new SalesReturnLineInput(regSaleLineObId, 1m)],
                        ReplacementLines: [new SalesInvoiceLineInput(mainVarId, 1m)],
                        ReplacementPayments:
                        [
                            new PaymentMethodAllocationInput(SalesPaymentMethod.CustomerCredit, 50m),
                            new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 25m)
                        ]),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, exExp.Outcome);

                await AssertAllSubledgersReconciledWithKnownG02OffsetAsync(accounting, BaseDate, expectedG02PreIntOffset, "INT-S06");
            }

            // =========================================================================
            // INT-S07: Payment Reversals (Customer & Supplier) on Cancellation Date (ACC-OQ-04)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // Void split customer payment (300.00) on 2026-06-16 (next day).
                var voidDate = BaseDate.AddDays(1);
                _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero));
                var voidCustPay = await sales.VoidPaymentAsync(new VoidSalesPaymentInput(custSplitPayId, "Bank bounced"), adminId);
                Assert.Equal(SalesOutcome.Succeeded, voidCustPay.Outcome);

                // Void initial supplier payment (400.00 BankTransfer) on 2026-06-16.
                var voidSupPay = await purchasing.VoidSupplierPaymentAsync(new VoidSupplierPaymentInput(initialSupPayId, "Ref typo"), adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, voidSupPay.Outcome);

                // INT-BUG-01 verification: GetInvoiceAsync MUST reflect 400.00 remaining (matching GL 2110 & Reconciliation).
                var invAfterVoid = (await purchasing.GetInvoiceAsync(pinvDiscountedId)).Value!;
                Assert.Equal(400m, invAfterVoid.RemainingBalance);
                Assert.Equal(0m, invAfterVoid.CreditDueInformational);

                // Re-record valid supplier payment (400.00 BankTransfer) on 2026-06-16 so AP settles back cleanly.
                var rePay = await purchasing.RecordSupplierPaymentAsync(
                    new RecordSupplierPaymentInput(pinvDiscountedId, 400m, voidDate, PaymentMethod.BankTransfer, $"RBNK-{tag}"),
                    adminId);
                Assert.Equal(PurchasingOutcome.Succeeded, rePay.Outcome);

                var invAfterRepay = (await purchasing.GetInvoiceAsync(pinvDiscountedId)).Value!;
                Assert.Equal(0m, invAfterRepay.RemainingBalance);

                await AssertAllSubledgersReconciledWithKnownG02OffsetAsync(accounting, voidDate, expectedG02PreIntOffset, "INT-S07");
            }

            // =========================================================================
            // INT-S08: Inventory Adjustments (5220, 5210, 5200, DEC-09-02) & Stocktake (0/1/2 JEs)
            // =========================================================================
            var finalDate = BaseDate.AddDays(1);
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // Negative-cost increase MUST still be rejected when flag is ON.
                var negInc = await inventory.PostManualAdjustmentAsync(
                    new ManualAdjustmentInput(altVarId, StockMovementDirection.Increase, 1m, "Neg test", TotalValue: -1m), adminId);
                Assert.Equal(InventoryOutcome.ValidationFailed, negInc.Outcome);
                Assert.Contains(negInc.Errors!, e => e.Code == "InvalidTotalValue");

                // Manual Increase (+2 altVarId, TotalValue 100.00 -> Dr 1130 / Cr 5220).
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostManualAdjustmentAsync(
                    new ManualAdjustmentInput(altVarId, StockMovementDirection.Increase, 2m, "Found stock", TotalValue: 100m), adminId)).Outcome);

                // Manual Decrease Shortage (-1 altVarId -> Dr 5210 / Cr 1130).
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostManualAdjustmentAsync(
                    new ManualAdjustmentInput(altVarId, StockMovementDirection.Decrease, 1m, "Missing item", AdjustmentCategory: AdjustmentCategory.Shortage), adminId)).Outcome);

                // Manual Decrease WriteOff (-1 altVarId -> Dr 5200 / Cr 1130).
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostManualAdjustmentAsync(
                    new ManualAdjustmentInput(altVarId, StockMovementDirection.Decrease, 1m, "Water damaged", AdjustmentCategory: AdjustmentCategory.WriteOff), adminId)).Outcome);

                // Mixed Stocktake (1 surplus mainVarId + 1 shortage altVarId + 1 zero-variance obVarId) => 2 JEs.
                var stId = (await inventory.CreateStocktakeDraftAsync(
                    new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [mainVarId, altVarId, obVarId]), adminId)).Value;
                var mainQty = await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == mainVarId).Select(b => b.QuantityOnHand).SingleAsync();
                var altQty = await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == altVarId).Select(b => b.QuantityOnHand).SingleAsync();
                var obQty = await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == obVarId).Select(b => b.QuantityOnHand).SingleAsync();

                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                    new SaveStocktakeCountsInput(stId, [
                        new StocktakeCountLineInput(mainVarId, mainQty + 1m),
                        new StocktakeCountLineInput(altVarId, altQty - 1m),
                        new StocktakeCountLineInput(obVarId, obQty)
                    ]))).Outcome);
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.PostStocktakeAsync(stId, adminId)).Outcome);

                var stJes = await db.JournalEntries.AsNoTracking()
                    .Where(e => e.SourceModule == InventoryPostingKeys.SourceModule && e.SourceDocumentId == stId)
                    .ToListAsync();
                Assert.Equal(2, stJes.Count);

                // Draft Stocktake cancel => ZERO GL entry.
                var cancelStId = (await inventory.CreateStocktakeDraftAsync(
                    new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [obVarId]), adminId)).Value;
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.CancelStocktakeAsync(cancelStId, adminId)).Outcome);
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == cancelStId));

                await AssertAllSubledgersReconciledWithKnownG02OffsetAsync(accounting, finalDate, expectedG02PreIntOffset, "INT-S08");
            }

            // =========================================================================
            // INT-S09: Duplicate Posting Prevention & Immutability Guards
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var engine = scope.ServiceProvider.GetRequiredService<IAccountingPostingEngine>();

                var sampleJe = await db.JournalEntries.AsNoTracking()
                    .FirstAsync(e => e.SourceModule == SalesPostingKeys.SourceModule && e.PostingKey == SalesPostingKeys.InvoiceRevenue);
                var seqBefore = await db.JournalNumberSequences.AsNoTracking().SingleAsync(s => s.FiscalYear == 2026);

                var dupPost = await engine.PostAsync(new JournalPostingRequest(
                    finalDate, JournalEntryType.Automatic, "Dup test",
                    sampleJe.SourceModule!, sampleJe.SourceDocumentType!, sampleJe.SourceDocumentId,
                    sampleJe.SourceDocumentNumber, sampleJe.PostingKey!, BaseClockUtc, adminId,
                    [
                        new JournalPostingLineRequest(null, AccountingMappingKeys.CashOnHand, 10m, 0m),
                        new JournalPostingLineRequest(null, AccountingMappingKeys.SalesRevenue, 0m, 10m)
                    ]));
                Assert.Equal(PostingOutcome.DuplicatePosting, dupPost.Outcome);
                Assert.Equal(seqBefore.LastNumber,
                    (await db.JournalNumberSequences.AsNoTracking().SingleAsync(s => s.FiscalYear == 2026)).LastNumber);

                // Double reversal MUST fail with AlreadyReversed.
                var reversedOriginalId = await db.JournalEntries.AsNoTracking()
                    .Where(e => e.IsReversal && e.ReversalOfJournalEntryId.HasValue)
                    .Select(e => e.ReversalOfJournalEntryId!.Value)
                    .FirstAsync();
                var dupRev = await engine.ReverseAsync(new JournalReversalRequest(reversedOriginalId, finalDate, "Double rev", BaseClockUtc, adminId));
                Assert.Equal(PostingOutcome.AlreadyReversed, dupRev.Outcome);

                // Immutability guard blocks modifying posted JournalEntry.
                var tracked = await db.JournalEntries.FirstAsync(e => e.Id == sampleJe.Id);
                db.Entry(tracked).Property(nameof(JournalEntry.Description)).CurrentValue = "Tampered";
                Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
                db.ChangeTracker.Clear();
            }

            // =========================================================================
            // INT-S10: Transaction Rollback & Failure Handling (Closed Period + Missing Cost)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var sales = scope.ServiceProvider.GetRequiredService<ISalesUseCases>();
                var purchasing = scope.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();

                // Zero-cost stock (Qty > 0, RemainingValue == 0.00): allowed under V1 zero-cost policy with 0.00 COGS & skipped InvoiceCogs JE.
                var uncostBal = StockBalance.Create(warehouseId, (await db.ProductVariants.AsNoTracking().Where(v => v.Id == legacyUncostedVarId).Select(v => EF.Property<Guid>(v, "ProductId")).SingleAsync()), legacyUncostedVarId, BaseClockUtc);
                uncostBal.ApplyMovement(StockMovementDirection.Increase, 2m, BaseClockUtc);
                db.StockBalances.Add(uncostBal);
                await db.SaveChangesAsync();

                var uncostSale = await sales.CompletePosSaleAsync(
                    new CompletePosSaleInput(
                        null, SaleType.Cash, finalDate, DiscountType.None, 0m,
                        [new SalesInvoiceLineInput(legacyUncostedVarId, 1m)],
                        [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 90m)]),
                    adminId);
                Assert.Equal(SalesOutcome.Succeeded, uncostSale.Outcome);
                Assert.Equal(1m, await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == legacyUncostedVarId).Select(b => b.QuantityOnHand).SingleAsync());
                Assert.Equal(0m, await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == legacyUncostedVarId).Select(b => b.RemainingValue).SingleAsync());
                Assert.False(await db.JournalEntries.AsNoTracking().AnyAsync(e => e.SourceDocumentId == uncostSale.Value && e.PostingKey == SalesPostingKeys.InvoiceCogs));

                // Closed monthly period (July 2026): Purchasing, Sales, and Inventory roll back atomically!
                var julyPeriodId = await db.AccountingPeriods.AsNoTracking()
                    .Where(p => p.FiscalYear == 2026 && p.Month == 7).Select(p => p.Id).SingleAsync();
                Assert.Equal(AccountingOutcome.Succeeded, (await accounting.ClosePeriodAsync(new ClosePeriodInput(julyPeriodId, "Rollback test"), adminId)).Outcome);

                try
                {
                    var closedDate = new DateOnly(2026, 7, 10);
                    _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 7, 10, 10, 0, 0, TimeSpan.Zero));

                    var closedPurId = (await purchasing.CreatePurchaseInvoiceDraftAsync(
                        new CreatePurchaseInvoiceInput(supBId, closedDate, [new PurchaseInvoiceLineInput(altVarId, 1m, 1m, 0m, 50m)]), adminId)).Value;
                    var closedPurRes = await purchasing.ApprovePurchaseInvoiceAsync(closedPurId, adminId);
                    Assert.NotEqual(PurchasingOutcome.Succeeded, closedPurRes.Outcome);
                    Assert.Equal(PurchaseInvoiceStatus.Draft,
                        await db.PurchaseInvoices.AsNoTracking().Where(i => i.Id == closedPurId).Select(i => i.Status).SingleAsync());
                    Assert.Equal(PurchasingOutcome.Succeeded, (await purchasing.CancelPurchaseInvoiceAsync(closedPurId, adminId)).Outcome);

                    var closedSaleRes = await sales.CompletePosSaleAsync(
                        new CompletePosSaleInput(
                            null, SaleType.Cash, closedDate, DiscountType.None, 0m,
                            [new SalesInvoiceLineInput(mainVarId, 1m)],
                            [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 200m)]),
                        adminId);
                    Assert.NotEqual(SalesOutcome.Succeeded, closedSaleRes.Outcome);

                    var closedInvRes = await inventory.PostManualAdjustmentAsync(
                        new ManualAdjustmentInput(altVarId, StockMovementDirection.Increase, 1m, "Closed test", TotalValue: 50m), adminId);
                    Assert.NotEqual(InventoryOutcome.Succeeded, closedInvRes.Outcome);
                }
                finally
                {
                    _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 6, 16, 9, 0, 0, TimeSpan.Zero));
                    Assert.Equal(AccountingOutcome.Succeeded, (await accounting.ReopenPeriodAsync(new ReopenPeriodInput(julyPeriodId, "Restore after INT-S10"), adminId)).Outcome);
                }
            }

            // =========================================================================
            // INT-S11: Cross-Module Concurrency (Sales + Purchase + Stocktake Approve/Cancel)
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();

                var stRaceId = (await inventory.CreateStocktakeDraftAsync(
                    new CreateStocktakeInput(StocktakeScopeType.Subset, ProductVariantIds: [mainVarId]), adminId)).Value;
                var liveMainQty = await db.StockBalances.AsNoTracking().Where(b => b.ProductVariantId == mainVarId).Select(b => b.QuantityOnHand).SingleAsync();
                Assert.Equal(InventoryOutcome.Succeeded, (await inventory.SaveStocktakeCountsAsync(
                    new SaveStocktakeCountsInput(stRaceId, [new StocktakeCountLineInput(mainVarId, liveMainQty + 1m)]))).Outcome);

                var t1 = Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().PostStocktakeAsync(stRaceId, adminId);
                });
                var t2 = Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    return await s.ServiceProvider.GetRequiredService<IInventoryUseCases>().CancelStocktakeAsync(stRaceId, adminId);
                });
                var t3 = Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    return await s.ServiceProvider.GetRequiredService<ISalesUseCases>().CompletePosSaleAsync(
                        new CompletePosSaleInput(
                            null, SaleType.Cash, finalDate, DiscountType.None, 0m,
                            [new SalesInvoiceLineInput(obVarId, 1m)],
                            [new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 150m)]),
                        adminId);
                });
                var t4 = Task.Run(async () =>
                {
                    using var s = _factory.Services.CreateScope();
                    var p = s.ServiceProvider.GetRequiredService<IPurchasingUseCases>();
                    var inv = (await p.CreatePurchaseInvoiceDraftAsync(
                        new CreatePurchaseInvoiceInput(supBId, finalDate, [new PurchaseInvoiceLineInput(obVarId, 1m, 1m, 0m, 95m)]), adminId)).Value;
                    return await p.ApprovePurchaseInvoiceAsync(inv, adminId);
                });

                await Task.WhenAll(t1, t2, t3, t4);

                // Exactly one of Post vs Cancel must succeed; never both!
                Assert.True((t1.Result.Outcome == InventoryOutcome.Succeeded) ^ (t2.Result.Outcome == InventoryOutcome.Succeeded));
                Assert.Equal(SalesOutcome.Succeeded, t3.Result.Outcome);
                Assert.Equal(PurchasingOutcome.Succeeded, t4.Result.Outcome);
            }

            // =========================================================================
            // INT-S12: Global GL Integrity, Financial Reports & Dashboard Parity
            // =========================================================================
            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
                var dashboard = scope.ServiceProvider.GetRequiredService<IDashboardUseCases>();

                // 12a. Every posted JE is balanced, unique, contiguous sequence numbers, zero duplicate idempotency keys.
                var allJes = await db.JournalEntries.Include(e => e.Lines).AsNoTracking().ToListAsync();
                Assert.NotEmpty(allJes);
                Assert.All(allJes.Where(e => e.Status == JournalEntryStatus.Posted), je =>
                {
                    Assert.True(je.TotalDebit > 0m);
                    Assert.Equal(je.TotalDebit, je.TotalCredit);
                    Assert.Equal(je.TotalDebit, je.Lines.Sum(l => l.Debit));
                    Assert.Equal(je.TotalCredit, je.Lines.Sum(l => l.Credit));
                    Assert.False(string.IsNullOrWhiteSpace(je.EntryNumber));
                });

                var nonRevDuplicates = allJes
                    .Where(e => e.Status == JournalEntryStatus.Posted && !e.IsReversal && e.SourceDocumentId.HasValue)
                    .GroupBy(e => (e.SourceModule, e.SourceDocumentType, e.SourceDocumentId, e.PostingKey))
                    .Where(g => g.Count() > 1)
                    .ToList();
                Assert.Empty(nonRevDuplicates);

                var seqNumbers = allJes.Where(e => e.Status == JournalEntryStatus.Posted)
                    .Select(e => int.Parse(e.EntryNumber!.Split('-')[2]))
                    .OrderBy(n => n)
                    .ToList();
                Assert.Equal(Enumerable.Range(1, seqNumbers.Count).ToList(), seqNumbers);
                var seq = await db.JournalNumberSequences.AsNoTracking().SingleAsync(s => s.FiscalYear == 2026);
                Assert.Equal(seqNumbers.Count, seq.LastNumber);

                // 12b. Trial Balance, Income Statement, Balance Sheet, Cash Flow Statement, Purchase Discount Report.
                var tb = (await accounting.GetTrialBalanceAsync(new TrialBalanceCriteria(CutoverDate, finalDate, IncludeZeroBalances: false))).Value!;
                Assert.True(tb.IsBalanced);
                Assert.Equal(tb.TotalClosingDebit, tb.TotalClosingCredit);

                var isRpt = (await accounting.GetIncomeStatementAsync(new IncomeStatementCriteria(CutoverDate, finalDate, IncludeZeroBalances: false))).Value!;
                var bsRpt = (await accounting.GetBalanceSheetAsync(new BalanceSheetCriteria(finalDate, IncludeZeroBalances: false))).Value!;
                var cfRpt = (await accounting.GetCashFlowStatementAsync(new CashFlowStatementCriteria(CutoverDate, finalDate))).Value!;
                var discRpt = (await accounting.GetPurchaseDiscountReportAsync(new PurchaseDiscountReportCriteria(CutoverDate, finalDate))).Value!;

                Assert.True(bsRpt.IsBalanced);
                Assert.Equal(0m, bsRpt.BalanceDifference);
                Assert.True(cfRpt.IsReconciled);
                Assert.Equal(0m, cfRpt.ReconciliationVariance);
                Assert.Equal(0m, await GetGlBalanceByCodeAsync(db, "5110", finalDate));
                Assert.Equal(230m, discRpt.NetDiscountsRecognized);

                // 12c. Dashboard parity with Financial Reports & Subledgers (ALL 3 flags active!).
                var dash = (await dashboard.GetSummaryAsync(new DashboardCriteria(CutoverDate, finalDate))).Value!;
                Assert.True(dash.Financial.HasPostedJournalEntries);
                Assert.True(dash.Financial.IsCutoverDateSet);
                Assert.True(dash.Financial.AllIntegrationsActive);
                Assert.True(dash.Financial.IsSalesIntegrationActive);
                Assert.True(dash.Financial.IsPurchasingIntegrationActive);
                Assert.True(dash.Financial.IsInventoryIntegrationActive);

                var glCashTotal =
                    await GetGlBalanceByCodeAsync(db, "1110", finalDate)
                    + await GetGlBalanceByCodeAsync(db, "1111", finalDate)
                    + await GetGlBalanceByCodeAsync(db, "1112", finalDate);

                Assert.Equal(glCashTotal, dash.Financial.CashAndBankBalance);
                Assert.Equal(glCashTotal, cfRpt.ClosingCash);
                Assert.Equal(isRpt.AdjustedGrossProfit, dash.Financial.GrossProfit);
                Assert.Equal(isRpt.TotalOperatingExpenses, dash.Financial.OperatingExpenses);
                Assert.Equal(isRpt.NetIncome, dash.Financial.NetIncome);
                Assert.Equal(isRpt.NetSales, dash.Sales.NetSales);

                await AssertAllSubledgersReconciledWithKnownG02OffsetAsync(accounting, finalDate, expectedG02PreIntOffset, "INT-S12");
                Assert.Equal(dash.Balances.CustomerReceivables, await GetGlBalanceByCodeAsync(db, "1120", finalDate));
                Assert.Equal(dash.Balances.CustomerCreditLiability, await GetGlBalanceByCodeAsync(db, "2120", finalDate));
                Assert.Equal(dash.Balances.SupplierCreditAdvances, await GetGlBalanceByCodeAsync(db, "1140", finalDate));
                Assert.Equal(dash.Balances.SupplierPayables + expectedG02PreIntOffset, await GetGlBalanceByCodeAsync(db, "2110", finalDate));
                Assert.Equal(dash.Inventory.TotalInventoryValue + expectedG02PreIntOffset, await GetGlBalanceByCodeAsync(db, "1130", finalDate));
            }
        }
        finally
        {
            // ALWAYS restore all three integration flags to false after isolated testing completes!
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await SetAllIntegrationFlagsAsync(db, isActive: false);

            var finalSettings = await db.AccountingSettings.AsNoTracking()
                .SingleAsync(s => s.Id == AccountingSettings.SingletonId);
            Assert.False(finalSettings.IsPurchasingIntegrationActive);
            Assert.False(finalSettings.IsSalesIntegrationActive);
            Assert.False(finalSettings.IsInventoryIntegrationActive);
        }
    }

    private async Task<(string AdminId, Guid WarehouseId)> ProvisionViaExplicitSeedWorkflowAsync()
    {
        bool adminExists;
        bool warehouseExists;
        bool accountingSeeded;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Int001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            adminExists = await db.Users.AsNoTracking().AnyAsync(u => u.UserName == "int001admin");
            warehouseExists = await db.Warehouses.AsNoTracking().AnyAsync(w => w.IsDefault && w.IsActive);
            accountingSeeded = await db.AccountingSettings.AsNoTracking().AnyAsync(s => s.Id == AccountingSettings.SingletonId)
                               && await db.Accounts.AsNoTracking().AnyAsync();
        }

        if (!adminExists || !warehouseExists || !accountingSeeded)
        {
            using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = true,
                HandleCookies = true
            });

            var seedHtml = await client.GetStringAsync($"/seed?token={Uri.EscapeDataString(Int001WebApplicationFactory.SeedAccessToken)}");
            var token = ExtractAntiforgeryToken(seedHtml);

            if (!adminExists)
            {
                using var adminPost = await client.PostAsync(
                    "/seed",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = token,
                        ["Username"] = "int001admin",
                        ["Password"] = "Int001AdminPass1!",
                        ["ConfirmPassword"] = "Int001AdminPass1!"
                    }));
                Assert.True(adminPost.IsSuccessStatusCode);
            }

            if (!warehouseExists)
            {
                using var whPost = await client.PostAsync(
                    "/seed/warehouse",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = token
                    }));
                Assert.Equal(HttpStatusCode.OK, whPost.StatusCode);
            }

            if (!accountingSeeded)
            {
                using var accPost = await client.PostAsync(
                    "/seed/accounting",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = token
                    }));
                Assert.Equal(HttpStatusCode.OK, accPost.StatusCode);
            }
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Int001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            // Verify repeat provisioning is a safe idempotent NoOp (zero duplicate accounts/mappings/periods).
            var provisioner = scope.ServiceProvider.GetRequiredService<IAccountingSeedProvisioner>();
            var repeat = await provisioner.ProvisionAsync();
            Assert.Equal(AccountingSeedOutcome.NoOp, repeat.Outcome);

            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync("int001admin");
            Assert.NotNull(admin);
            var warehouseId = await db.Warehouses.AsNoTracking()
                .Where(w => w.IsDefault && w.IsActive)
                .Select(w => w.Id)
                .SingleAsync();

            Assert.Equal(29, await db.Accounts.CountAsync());
            Assert.Equal(19, await db.AccountMappings.CountAsync());
            Assert.Equal(13, await db.AccountingPeriods.CountAsync(p => p.FiscalYear == 2026));

            return (admin!.Id, warehouseId);
        }
    }

    private static async Task<Guid> CreateVariantAsync(ICatalogUseCases catalog, Guid categoryId, string sku, decimal price)
    {
        var prod = await catalog.CreateProductAsync(new CreateProductInput(
            $"Prod-{sku}", categoryId, null, null,
            [new CreateVariantInput(sku, price, null, "M", "Navy")]));
        Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
        return (await catalog.GetProductAsync(prod.Value)).Value!.Variants.Single().Id;
    }

    private static async Task SetAllIntegrationFlagsAsync(ApplicationDbContext db, bool isActive)
    {
        var flag = isActive;
        await db.Database.ExecuteSqlAsync(
            $"UPDATE AccountingSettings SET IsPurchasingIntegrationActive = {flag}, IsSalesIntegrationActive = {flag}, IsInventoryIntegrationActive = {flag} WHERE Id = 1");
    }

    private static async Task SetPurchasingFlagAsync(ApplicationDbContext db, bool isActive)
    {
        var flag = isActive;
        await db.Database.ExecuteSqlAsync(
            $"UPDATE AccountingSettings SET IsPurchasingIntegrationActive = {flag} WHERE Id = 1");
    }

    private static async Task<decimal> GetGlBalanceByCodeAsync(ApplicationDbContext db, string code, DateOnly asOfDate)
    {
        var acc = await db.Accounts.AsNoTracking().SingleAsync(a => a.Code == code);
        var sign = acc.NormalBalance == NormalBalance.Debit ? 1m : -1m;
        var net = await db.JournalEntryLines.AsNoTracking()
            .Where(l => l.AccountId == acc.Id)
            .Join(
                db.JournalEntries.AsNoTracking().Where(e => e.Status == JournalEntryStatus.Posted && e.EntryDate <= asOfDate),
                l => l.JournalEntryId,
                e => e.Id,
                (l, _) => (l.Debit - l.Credit) * sign)
            .SumAsync();
        return MoneyValidation.Round2(net);
    }

    private static async Task AssertAllSubledgersReconciledAsync(IAccountingUseCases accounting, DateOnly asOfDate, string step)
    {
        var recon = (await accounting.GetSubledgerReconciliationAsync(asOfDate)).Value!;
        foreach (var item in recon.Items)
        {
            Assert.True(
                item.Variance == 0m,
                $"[{step}] {item.MappingKey} ({item.AccountCode}) variance expected 0.00, actual {item.Variance:F2} (GL={item.GlBalance:F2}, Sub={item.SubledgerBalance:F2}).");
        }
    }

    private static async Task AssertAllSubledgersReconciledWithKnownG02OffsetAsync(
        IAccountingUseCases accounting, DateOnly asOfDate, decimal expectedG02Offset, string step)
    {
        var recon = (await accounting.GetSubledgerReconciliationAsync(asOfDate)).Value!;
        foreach (var item in recon.Items)
        {
            var expected = item.MappingKey is AccountingMappingKeys.AccountsPayable or AccountingMappingKeys.Inventory
                ? expectedG02Offset
                : 0m;
            Assert.True(
                item.Variance == expected,
                $"[{step}] {item.MappingKey} ({item.AccountCode}) variance expected {expected:F2}, actual {item.Variance:F2} (GL={item.GlBalance:F2}, Sub={item.SubledgerBalance:F2}).");
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Could not locate __RequestVerificationToken in HTML.");
        return match.Groups[1].Value;
    }
}
