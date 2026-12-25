using System.Net;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class FinancialReportsSqlTests
{
    private static readonly DateTimeOffset TestTsUtc = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly Acc001WebApplicationFactory _factory;

    public FinancialReportsSqlTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Acc001SqlServerFact]
    public async Task BaselineReports_MatchIndependentSqlAndTrialBalanceWithZeroVariance()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

        var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
        var connStr = db.Database.GetConnectionString()!;

        var fromDate = new DateOnly(2026, 1, 1);
        var toDate = new DateOnly(2026, 12, 31);

        var isRes = await accounting.GetIncomeStatementAsync(new IncomeStatementCriteria(fromDate, toDate, IncludeZeroBalances: false));
        Assert.Equal(AccountingOutcome.Succeeded, isRes.Outcome);
        var income = isRes.Value!;

        var isWithZeroRes = await accounting.GetIncomeStatementAsync(new IncomeStatementCriteria(fromDate, toDate, IncludeZeroBalances: true));
        Assert.Equal(AccountingOutcome.Succeeded, isWithZeroRes.Outcome);
        var incomeWithZero = isWithZeroRes.Value!;

        var bsRes = await accounting.GetBalanceSheetAsync(new BalanceSheetCriteria(toDate, IncludeZeroBalances: false));
        Assert.Equal(AccountingOutcome.Succeeded, bsRes.Outcome);
        var bs = bsRes.Value!;

        var cfRes = await accounting.GetCashFlowStatementAsync(new CashFlowStatementCriteria(fromDate, toDate));
        Assert.Equal(AccountingOutcome.Succeeded, cfRes.Outcome);
        var cf = cfRes.Value!;

        var pdRes = await accounting.GetPurchaseDiscountReportAsync(new PurchaseDiscountReportCriteria(fromDate, toDate));
        Assert.Equal(AccountingOutcome.Succeeded, pdRes.Outcome);
        var pd = pdRes.Value!;

        var tbRes = await accounting.GetTrialBalanceAsync(new TrialBalanceCriteria(fromDate, toDate, IncludeZeroBalances: false));
        Assert.Equal(AccountingOutcome.Succeeded, tbRes.Outcome);
        var tb = tbRes.Value!;
        Assert.True(tb.IsBalanced);

        // Independent raw SQL checks (bypasses AccountingStore & FinancialReportBuilder completely).
        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await AssertDbNameAsync(conn);

        var rawNetByCode = await QueryPostedNetByCodeAsync(conn, fromDate, toDate, excludeOpeningBalance: true);
        var rawCumByCode = await QueryPostedNetByCodeAsync(conn, null, toDate, excludeOpeningBalance: false);
        var rawOpeningCash = await QueryOpeningBalanceCashAsync(conn, fromDate, toDate);
        var (rawPdGross, rawPdReversed) = await QueryRawPurchaseDiscountsAsync(conn, fromDate, toDate);
        var draftCount = await QueryScalarIntAsync(conn, "SELECT COUNT(*) FROM JournalEntries WHERE Status = 1;");
        Assert.Equal(4, draftCount);

        decimal NetCrDr(Dictionary<string, decimal> map, string code) =>
            map.TryGetValue(code, out var drMinusCr) ? -drMinusCr : 0m;
        decimal NetDrCr(Dictionary<string, decimal> map, string code) =>
            map.TryGetValue(code, out var drMinusCr) ? drMinusCr : 0m;

        // 1. Income Statement parity against raw SQL (Drafts & OpeningBalance excluded).
        var expGrossSales = NetCrDr(rawNetByCode, "4100");
        var expSalesReturns = NetDrCr(rawNetByCode, "4110");
        var expSalesDiscounts = NetDrCr(rawNetByCode, "4120");
        var expNetSales = expGrossSales - expSalesReturns - expSalesDiscounts;
        var expCogs = NetDrCr(rawNetByCode, "5100");
        var expPdClearing = NetCrDr(rawNetByCode, "5110");
        var expTotalCogs = expCogs - expPdClearing;
        var expGrossProfit = expNetSales - expTotalCogs;
        var expInvAdj = NetDrCr(rawNetByCode, "5200") + NetDrCr(rawNetByCode, "5210") - NetCrDr(rawNetByCode, "5220");
        var expAdjGrossProfit = expGrossProfit - expInvAdj;

        Assert.Equal(expGrossSales, income.GrossSales);
        Assert.Equal(expSalesReturns, income.SalesReturns);
        Assert.Equal(expSalesDiscounts, income.SalesDiscounts);
        Assert.Equal(expNetSales, income.NetSales);
        Assert.Equal(expTotalCogs, income.TotalCogs);
        Assert.Equal(expGrossProfit, income.GrossProfit);
        Assert.Equal(expInvAdj, income.NetInventoryAdjustments);
        Assert.Equal(expAdjGrossProfit, income.AdjustedGrossProfit);
        Assert.Equal(expAdjGrossProfit - income.TotalOperatingExpenses, income.NetIncome);

        // Zero-balance toggle shows 5110 clearing account and all zero-activity Revenue/Expense leaves.
        Assert.Contains(incomeWithZero.CogsLines, l => l.Code == "5110");
        Assert.True(incomeWithZero.RevenueLines.Count >= income.RevenueLines.Count);
        Assert.DoesNotContain(income.RevenueLines, l => l.Amount == 0m);

        // 2. Balance Sheet parity against raw SQL & TrialBalance.
        var expCash = NetDrCr(rawCumByCode, "1110") + NetDrCr(rawCumByCode, "1111") + NetDrCr(rawCumByCode, "1112");
        var expAssets = NetDrCr(rawCumByCode, "1110") + NetDrCr(rawCumByCode, "1111") + NetDrCr(rawCumByCode, "1112")
            + NetDrCr(rawCumByCode, "1120") + NetDrCr(rawCumByCode, "1130") + NetDrCr(rawCumByCode, "1140");
        var expLiabilities = NetCrDr(rawCumByCode, "2110") + NetCrDr(rawCumByCode, "2120");
        var expObe = NetCrDr(rawCumByCode, "3900");

        Assert.Equal(expAssets, bs.TotalAssets);
        Assert.Equal(expLiabilities, bs.TotalLiabilities);
        Assert.Equal(expObe, bs.OpeningBalanceEquityAmount);
        Assert.Equal(expObe != 0m, bs.HasNonZeroOpeningBalanceEquity);
        Assert.Equal(0m, bs.PriorYearsUnclosedEarnings);
        Assert.Equal(income.NetIncome, bs.CurrentYearEarnings);
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilitiesAndEquity);
        Assert.Equal(0m, bs.BalanceDifference);
        Assert.True(bs.IsBalanced);

        // AccountLedger drill-down parity for every non-zero postable Balance Sheet leaf.
        var allBsLeaves = bs.CurrentAssetNodes
            .Concat(bs.OtherAssetNodes)
            .Concat(bs.CurrentLiabilityNodes)
            .Concat(bs.OtherLiabilityNodes)
            .Concat(bs.EquityNodes)
            .Where(n => n.IsPostable && n.AccountId.HasValue);

        foreach (var leaf in allBsLeaves)
        {
            var ledgerRes = await accounting.GetAccountLedgerAsync(
                new AccountLedgerCriteria(leaf.AccountId!.Value, bs.DrillDownFromDate, bs.AsOfDate, PageNumber: 1, PageSize: 100));
            Assert.Equal(AccountingOutcome.Succeeded, ledgerRes.Outcome);
            var signedClosing = ledgerRes.Value!.Account.AccountType == AccountType.Asset
                ? (ledgerRes.Value.Account.NormalBalance == NormalBalance.Debit ? ledgerRes.Value.ClosingBalance : -ledgerRes.Value.ClosingBalance)
                : (ledgerRes.Value.Account.NormalBalance == NormalBalance.Credit ? ledgerRes.Value.ClosingBalance : -ledgerRes.Value.ClosingBalance);
            Assert.Equal(leaf.Amount, signedClosing);
        }

        // 3. Cash Flow Statement parity & reconciliation (no balancing plug).
        Assert.Equal(0m, cf.OpeningCash);
        Assert.Equal(rawOpeningCash, cf.OpeningCashEstablished);
        Assert.Equal(income.NetIncome, cf.NetIncome);
        Assert.Equal(expCash, cf.ClosingCash);
        Assert.Equal(expCash, cf.ActualNetCashChange);
        Assert.Equal(cf.ActualNetCashChange, cf.ReconciledNetCashChange);
        Assert.Equal(0m, cf.ReconciliationVariance);
        Assert.True(cf.IsReconciled);
        Assert.False(cf.HasUnclassifiedItems);
        Assert.Equal(0m, cf.InvestingCashFlow);

        // 4. Purchase Discount Report parity (Recognition - Reversal strictly; Allocation excluded).
        Assert.Equal(rawPdGross, pd.GrossDiscountsRecognized);
        Assert.Equal(rawPdReversed, pd.DiscountsReversedOnReturns);
        Assert.Equal(rawPdGross - rawPdReversed, pd.NetDiscountsRecognized);

        // 5. Period Warning metadata (all 2026 periods Open; 2, 3, 12 Reopened).
        Assert.True(income.PeriodWarning.HasOpenPeriods);
        Assert.True(income.PeriodWarning.HasReopenedPeriods);
        Assert.Contains("2026-02", income.PeriodWarning.AffectedPeriodLabels);
        Assert.Contains("2026-03", income.PeriodWarning.AffectedPeriodLabels);
        Assert.Contains("2026-12", income.PeriodWarning.AffectedPeriodLabels);
        Assert.True(bs.PeriodWarning.HasOpenPeriods);
        Assert.True(cf.PeriodWarning.HasReopenedPeriods);
    }

    [Acc001SqlServerFact]
    public async Task SyntheticMultiYearAndEdgeCases_VerifyAllPhase10RulesAndCleanUp()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        var accounting = scope.ServiceProvider.GetRequiredService<IAccountingUseCases>();
        var connStr = db.Database.GetConnectionString()!;

        var createdAccountIds = new List<Guid>(); // delete in reverse (children before parents)
        var createdJournalIds = new List<Guid>();
        var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        await using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        await AssertDbNameAsync(conn);

        try
        {
            var actorId = await QueryScalarStringAsync(conn, "SELECT TOP 1 Id FROM AspNetUsers ORDER BY Id;");
            var periodId = await QueryScalarGuidAsync(conn, "SELECT Id FROM AccountingPeriods WHERE FiscalYear = 2026 AND Month = 6;");

            var accByCode = await LoadAccountMapAsync(conn);

            // Create isolated synthetic accounts:
            // - 1110-T{tag}: Cash sub-account under 1110 (DEC-10-06)
            // - 1500-T{tag}: Custom Fixed Assets group under 1000
            // - 1510-T{tag}: Custom Equipment leaf under 1500-T{tag} (DEC-10-05 + Unclassified CF)
            // - 2510-T{tag}: Custom Long-Term Loan leaf under 2000 (DEC-10-05)
            // - 5310-T{tag}: Custom Rent leaf under 5300 Operating Expenses (DEC-10-04)
            var cashSubId = await InsertAccountAsync(conn, createdAccountIds, $"1110-T{tag}", $"Drawer-{tag}", $"درج-{tag}", accByCode["1110"], (int)AccountType.Asset, (int)NormalBalance.Debit, true, actorId);
            var fixedGrpId = await InsertAccountAsync(conn, createdAccountIds, $"1500-T{tag}", $"FixedAssets-{tag}", $"أصول ثابتة-{tag}", accByCode["1000"], (int)AccountType.Asset, (int)NormalBalance.Debit, false, actorId);
            var equipId = await InsertAccountAsync(conn, createdAccountIds, $"1510-T{tag}", $"Equipment-{tag}", $"معدات-{tag}", fixedGrpId, (int)AccountType.Asset, (int)NormalBalance.Debit, true, actorId);
            var loanId = await InsertAccountAsync(conn, createdAccountIds, $"2510-T{tag}", $"LongTermLoan-{tag}", $"قرض-{tag}", accByCode["2000"], (int)AccountType.Liability, (int)NormalBalance.Credit, true, actorId);
            var rentId = await InsertAccountAsync(conn, createdAccountIds, $"5310-T{tag}", $"Rent-{tag}", $"إيجار-{tag}", accByCode["5300"], (int)AccountType.Expense, (int)NormalBalance.Debit, true, actorId);

            // 1. Prior-year (2025-06-15) P&L: Cash Sale 2,000, Rent 500 -> PriorYearsUnclosedEarnings = 1,500
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-01", new DateOnly(2025, 6, 15), 2025, periodId,
                JournalEntryType.Automatic, DiscountPostingRole.None, $"PriorYearSale-{tag}", actorId,
                [(accByCode["1110"], "1110", "Cash", 2000m, 0m), (accByCode["4100"], "4100", "Sales", 0m, 2000m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-02", new DateOnly(2025, 6, 15), 2025, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"PriorYearRent-{tag}", actorId,
                [(rentId, $"5310-T{tag}", "Rent", 500m, 0m), (accByCode["1110"], "1110", "Cash", 0m, 500m)]);

            // 2. June 2026 OpeningBalance inside [2026-06-01, 2026-06-30]: Cash 1,000, Inv 3,000, OBE 4,000
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-03", new DateOnly(2026, 6, 2), 2026, periodId,
                JournalEntryType.OpeningBalance, DiscountPostingRole.None, $"JunOB-{tag}", actorId,
                [
                    (accByCode["1110"], "1110", "Cash", 1000m, 0m),
                    (accByCode["1130"], "1130", "Inventory", 3000m, 0m),
                    (accByCode["3900"], "3900", "OBE", 0m, 4000m)
                ]);

            // 3. June 2026 Cash-paired Capital Injection (+5,000 Financing)
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-04", new DateOnly(2026, 6, 5), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"CapCash-{tag}", actorId,
                [(accByCode["1111"], "1111", "Bank", 5000m, 0m), (accByCode["3100"], "3100", "Capital", 0m, 5000m)]);

            // 4. June 2026 Non-cash Donated Inventory (Disclosed ONLY; NOT Financing, NOT WC!)
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-05", new DateOnly(2026, 6, 6), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"CapNonCash-{tag}", actorId,
                [(accByCode["1130"], "1130", "Inventory", 2500m, 0m), (accByCode["3100"], "3100", "Capital", 0m, 2500m)]);

            // 5. June 2026 Internal Cash Transfer (1110 -> 1110-T sub-account, 800.00 excluded from net CF)
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-06", new DateOnly(2026, 6, 10), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"CashTransfer-{tag}", actorId,
                [(cashSubId, $"1110-T{tag}", "Drawer", 800m, 0m), (accByCode["1110"], "1110", "Cash", 0m, 800m)]);

            // 6. June 2026 Custom Fixed Asset Purchase (-4,000 Unclassified CF) & Long-Term Loan (+10,000 Unclassified CF)
            var equipJeId = await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-07", new DateOnly(2026, 6, 12), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"BuyEquip-{tag}", actorId,
                [(equipId, $"1510-T{tag}", "Equipment", 4000m, 0m), (accByCode["1111"], "1111", "Bank", 0m, 4000m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-08", new DateOnly(2026, 6, 13), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"TakeLoan-{tag}", actorId,
                [(accByCode["1111"], "1111", "Bank", 10000m, 0m), (loanId, $"2510-T{tag}", "Loan", 0m, 10000m)]);

            // 7. June 2026 Cash Sale (1,200) + Manual closing transfer to 3200 Retained Earnings (600)
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-09", new DateOnly(2026, 6, 15), 2026, periodId,
                JournalEntryType.Automatic, DiscountPostingRole.None, $"JunSale-{tag}", actorId,
                [(accByCode["1110"], "1110", "Cash", 1200m, 0m), (accByCode["4100"], "4100", "Sales", 0m, 1200m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-10", new DateOnly(2026, 6, 20), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"ManualClose-{tag}", actorId,
                [(accByCode["4100"], "4100", "Sales", 600m, 0m), (accByCode["3200"], "3200", "RE", 0m, 600m)]);

            // 8. June 2026 Rent expense (300) + Reversal JE (300) -> nets to 0
            var origRentJeId = await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-11", new DateOnly(2026, 6, 18), 2026, periodId,
                JournalEntryType.Manual, DiscountPostingRole.None, $"JunRent-{tag}", actorId,
                [(rentId, $"5310-T{tag}", "Rent", 300m, 0m), (accByCode["1110"], "1110", "Cash", 0m, 300m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-12", new DateOnly(2026, 6, 25), 2026, periodId,
                JournalEntryType.Reversal, DiscountPostingRole.None, $"RevJunRent-{tag}", actorId,
                [(accByCode["1110"], "1110", "Cash", 300m, 0m), (rentId, $"5310-T{tag}", "Rent", 0m, 300m)],
                reversalOfId: origRentJeId);

            // 9. June 2026 Purchase Discount Recognition (200), Allocation (200 - excluded!), Reversal (50)
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-13", new DateOnly(2026, 6, 22), 2026, periodId,
                JournalEntryType.Automatic, DiscountPostingRole.Recognition, $"PdRec-{tag}", actorId,
                [(accByCode["1130"], "1130", "Inventory", 1000m, 0m), (accByCode["2110"], "2110", "AP", 0m, 800m), (accByCode["5110"], "5110", "PD", 0m, 200m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-14", new DateOnly(2026, 6, 22), 2026, periodId,
                JournalEntryType.Automatic, DiscountPostingRole.Allocation, $"PdAlloc-{tag}", actorId,
                [(accByCode["5110"], "5110", "PD", 200m, 0m), (accByCode["1130"], "1130", "Inventory", 0m, 200m)]);
            await InsertPostedJeAsync(conn, createdJournalIds, $"JE-T10-{tag}-15", new DateOnly(2026, 6, 24), 2026, periodId,
                JournalEntryType.Automatic, DiscountPostingRole.Reversal, $"PdRev-{tag}", actorId,
                [(accByCode["5110"], "5110", "PD", 50m, 0m), (accByCode["2110"], "2110", "AP", 200m, 0m), (accByCode["1130"], "1130", "Inventory", 0m, 250m)]);

            var junFrom = new DateOnly(2026, 6, 1);
            var junTo = new DateOnly(2026, 6, 30);

            // Assert Income Statement (June 2026):
            // Sales = 1,200 - 600 (manual close) = 600; 5110 clearing = 200 - 200 - 50 = -50 credit -> TotalCogs = +50;
            // Rent = 300 - 300 = 0; NetIncome = 600 - 50 = 550.
            // OpeningBalance JE excluded!
            var isRes = (await accounting.GetIncomeStatementAsync(new IncomeStatementCriteria(junFrom, junTo, IncludeZeroBalances: false))).Value!;
            Assert.Equal(600m, isRes.NetSales);
            Assert.Equal(50m, isRes.TotalCogs);
            Assert.Equal(0m, isRes.TotalOperatingExpenses);
            Assert.Equal(550m, isRes.NetIncome);

            // Assert Balance Sheet (as of 2026-06-30):
            var bsRes = (await accounting.GetBalanceSheetAsync(new BalanceSheetCriteria(junTo, IncludeZeroBalances: false))).Value!;
            Assert.Equal(1500m, bsRes.PriorYearsUnclosedEarnings);
            Assert.Equal(550m, bsRes.CurrentYearEarnings);
            Assert.Equal(4000m, bsRes.OtherAssetsTotal);
            Assert.Equal(10000m, bsRes.OtherLiabilitiesTotal);
            Assert.DoesNotContain(bsRes.OtherAssetNodes, n => n.Code == "1000");
            Assert.DoesNotContain(bsRes.OtherLiabilityNodes, n => n.Code == "2000");
            Assert.Contains(bsRes.OtherAssetNodes, n => n.AccountId == fixedGrpId && n.Amount == 4000m);
            Assert.Contains(bsRes.OtherAssetNodes, n => n.AccountId == equipId && n.Amount == 4000m);
            Assert.Contains(bsRes.OtherLiabilityNodes, n => n.AccountId == loanId && n.Amount == 10000m);
            Assert.True(bsRes.IsBalanced);
            Assert.Equal(0m, bsRes.BalanceDifference);

            // Assert Cash Flow Statement (June 2026):
            // Cash delta in June: +1,000 (OB) + 5,000 (Cap) + 0 (Transfer) - 4,000 (Equip) + 10,000 (Loan) + 1,200 (Sale) - 300 + 300 = +13,200.
            var cfRes = (await accounting.GetCashFlowStatementAsync(new CashFlowStatementCriteria(junFrom, junTo))).Value!;
            Assert.Equal(1000m, cfRes.OpeningCashEstablished);
            Assert.Equal(800m, cfRes.InternalCashTransferGrossTotal);
            Assert.Equal(5000m, cfRes.FinancingCashFlow);
            Assert.Equal(2, cfRes.NonCashDisclosures.Count); // donated inv + manual close to 3200
            Assert.True(cfRes.HasUnclassifiedItems);
            Assert.Contains(cfRes.UnclassifiedItems, u => u.AccountId == equipId && u.JournalEntryId == equipJeId && u.Amount == -4000m);
            Assert.Contains(cfRes.UnclassifiedItems, u => u.AccountId == loanId && u.Amount == 10000m);
            Assert.Equal(6000m, cfRes.UnclassifiedCashFlow);
            Assert.Equal(13200m, cfRes.ActualNetCashChange);
            Assert.Equal(13200m, cfRes.ReconciledNetCashChange);
            Assert.Equal(0m, cfRes.ReconciliationVariance);
            Assert.True(cfRes.IsReconciled);

            // Assert Purchase Discount Report (June 2026): Recognition 200 - Reversal 50 = 150 (Allocation excluded).
            var pdRes = (await accounting.GetPurchaseDiscountReportAsync(new PurchaseDiscountReportCriteria(junFrom, junTo))).Value!;
            Assert.Equal(200m, pdRes.GrossDiscountsRecognized);
            Assert.Equal(50m, pdRes.DiscountsReversedOnReturns);
            Assert.Equal(150m, pdRes.NetDiscountsRecognized);

            // Assert Prior-Year Operating Expense Hierarchy (2025-06-01..2025-06-30):
            var pyIs = (await accounting.GetIncomeStatementAsync(new IncomeStatementCriteria(new DateOnly(2025, 6, 1), new DateOnly(2025, 6, 30)))).Value!;
            Assert.Equal(2000m, pyIs.NetSales);
            Assert.Equal(500m, pyIs.TotalOperatingExpenses);
            Assert.Equal(1500m, pyIs.NetIncome);
            Assert.DoesNotContain(pyIs.OperatingExpenseNodes, n => n.Code == "5000");
            Assert.Contains(pyIs.OperatingExpenseNodes, n => n.Code == "5300" && n.Amount == 500m);
            Assert.Contains(pyIs.OperatingExpenseNodes, n => n.AccountId == rentId && n.Amount == 500m);
        }
        finally
        {
            await AssertDbNameAsync(conn);
            if (createdJournalIds.Count > 0)
            {
                await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
                try
                {
                    var ids = createdJournalIds.Distinct().ToList();
                    var p = BuildGuidParams(ids, out var names);
                    // Clear ReversalOfJournalEntryId before deleting originals & reversals
                    await ExecAsync(conn, tx, $"UPDATE JournalEntries SET ReversalOfJournalEntryId = NULL WHERE Id IN ({names}) AND IsReversal = 0;", p);
                    await ExecAsync(conn, tx, $"DELETE FROM JournalEntryLines WHERE JournalEntryId IN ({names});", p);
                    await ExecAsync(conn, tx, $"DELETE FROM JournalEntries WHERE Id IN ({names});", p);

                    if (createdAccountIds.Count > 0)
                    {
                        for (var i = createdAccountIds.Count - 1; i >= 0; i--)
                        {
                            await ExecAsync(conn, tx, "DELETE FROM Accounts WHERE Id = @id;", ("@id", createdAccountIds[i]));
                        }
                    }

                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }
        }
    }

    [Acc001SqlServerFact]
    public async Task FinancialReportWebRoutes_RedirectUnauthenticatedRequestsToLogin()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        foreach (var path in new[]
                 {
                     "/Accounting/IncomeStatement",
                     "/Accounting/BalanceSheet",
                     "/Accounting/CashFlowStatement",
                     "/Reports/SalesReport",
                     "/Reports/InventoryReport",
                     "/Reports/PartyBalances"
                 })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.NotNull(response.Headers.Location);
            Assert.Contains("/Account/Login", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task AssertDbNameAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DB_NAME();";
        var dbName = (string?)await cmd.ExecuteScalarAsync();
        if (!string.Equals(dbName, Acc001SqlServerFactAttribute.DedicatedDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"ABORT: expected '{Acc001SqlServerFactAttribute.DedicatedDatabaseName}', got '{dbName}'.");
        }
    }

    private static async Task<Dictionary<string, decimal>> QueryPostedNetByCodeAsync(
        SqlConnection conn, DateOnly? fromDate, DateOnly toDate, bool excludeOpeningBalance)
    {
        var sql = """
            SELECT a.Code, SUM(l.Debit - l.Credit) AS NetDrCr
            FROM JournalEntryLines l
            INNER JOIN JournalEntries e ON e.Id = l.JournalEntryId
            INNER JOIN Accounts a ON a.Id = l.AccountId
            WHERE e.Status = 2
              AND e.EntryDate <= @toDate
            """
            + (fromDate.HasValue ? " AND e.EntryDate >= @fromDate" : "")
            + (excludeOpeningBalance ? " AND e.EntryType <> 3" : "")
            + " GROUP BY a.Code;";

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.Add(new SqlParameter("@toDate", toDate));
        if (fromDate.HasValue) cmd.Parameters.Add(new SqlParameter("@fromDate", fromDate.Value));

        var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            map[reader.GetString(0)] = reader.GetDecimal(1);
        }

        return map;
    }

    private static async Task<decimal> QueryOpeningBalanceCashAsync(SqlConnection conn, DateOnly fromDate, DateOnly toDate)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT ISNULL(SUM(l.Debit - l.Credit), 0)
            FROM JournalEntryLines l
            INNER JOIN JournalEntries e ON e.Id = l.JournalEntryId
            INNER JOIN Accounts a ON a.Id = l.AccountId
            WHERE e.Status = 2
              AND e.EntryType = 3
              AND e.EntryDate >= @fromDate
              AND e.EntryDate <= @toDate
              AND a.Code IN ('1110', '1111', '1112');
            """;
        cmd.Parameters.Add(new SqlParameter("@fromDate", fromDate));
        cmd.Parameters.Add(new SqlParameter("@toDate", toDate));
        return Convert.ToDecimal(await cmd.ExecuteScalarAsync());
    }

    private static async Task<(decimal Gross, decimal Reversed)> QueryRawPurchaseDiscountsAsync(
        SqlConnection conn, DateOnly fromDate, DateOnly toDate)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                ISNULL(SUM(CASE WHEN e.DiscountPostingRole = 1 THEN l.Credit - l.Debit ELSE 0 END), 0) AS GrossRec,
                ISNULL(SUM(CASE WHEN e.DiscountPostingRole = 3 THEN l.Debit - l.Credit ELSE 0 END), 0) AS Reversed
            FROM JournalEntryLines l
            INNER JOIN JournalEntries e ON e.Id = l.JournalEntryId
            INNER JOIN AccountMappings m ON m.AccountId = l.AccountId AND m.MappingKey = 'PURCHASE_DISCOUNTS'
            WHERE e.Status = 2
              AND e.EntryDate >= @fromDate
              AND e.EntryDate <= @toDate
              AND e.DiscountPostingRole IN (1, 3);
            """;
        cmd.Parameters.Add(new SqlParameter("@fromDate", fromDate));
        cmd.Parameters.Add(new SqlParameter("@toDate", toDate));
        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetDecimal(0), reader.GetDecimal(1));
    }

    private static async Task<Dictionary<string, Guid>> LoadAccountMapAsync(SqlConnection conn)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Code, Id FROM Accounts;";
        var map = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            map[reader.GetString(0)] = reader.GetGuid(1);
        }

        return map;
    }

    private static async Task<Guid> InsertAccountAsync(
        SqlConnection conn, List<Guid> tracker,
        string code, string nameEn, string nameAr, Guid parentId,
        int accountType, int normalBalance, bool isPostable, string actorId)
    {
        var id = Guid.NewGuid();
        await ExecStandaloneAsync(conn,
            """
            INSERT INTO Accounts (Id, Code, NormalizedCode, NameEn, NameAr, ParentAccountId, AccountType, NormalBalance,
                                  IsPostable, IsSystemAccount, IsActive, CreatedAtUtc, CreatedByUserId)
            VALUES (@id, @code, @norm, @en, @ar, @parent, @type, @nb, @post, 0, 1, @ts, @uid);
            """,
            ("@id", id), ("@code", code), ("@norm", code.ToUpperInvariant()),
            ("@en", nameEn), ("@ar", nameAr), ("@parent", parentId),
            ("@type", accountType), ("@nb", normalBalance), ("@post", isPostable),
            ("@ts", TestTsUtc), ("@uid", actorId));
        tracker.Add(id);
        return id;
    }

    private static async Task<Guid> InsertPostedJeAsync(
        SqlConnection conn, List<Guid> tracker,
        string entryNumber, DateOnly entryDate, int fiscalYear, Guid periodId,
        JournalEntryType entryType, DiscountPostingRole discountRole, string description, string actorId,
        (Guid AccountId, string Code, string Name, decimal Debit, decimal Credit)[] lines,
        Guid? reversalOfId = null)
    {
        var id = Guid.NewGuid();
        var totalDr = lines.Sum(l => l.Debit);
        var totalCr = lines.Sum(l => l.Credit);

        await ExecStandaloneAsync(conn,
            """
            INSERT INTO JournalEntries (Id, EntryNumber, EntryDate, FiscalYear, AccountingPeriodId, Currency,
                                        EntryType, Status, Description, TotalDebit, TotalCredit,
                                        DiscountPostingRole, IsReversal, ReversalOfJournalEntryId,
                                        CreatedAtUtc, CreatedByUserId, PostedAtUtc, PostedByUserId)
            VALUES (@id, @num, @dt, @fy, @pid, 'EGP', @type, 2, @desc, @dr, @cr,
                    @drole, @isRev, @revOf, @ts, @uid, @ts, @uid);
            """,
            ("@id", id), ("@num", entryNumber), ("@dt", entryDate), ("@fy", fiscalYear), ("@pid", periodId),
            ("@type", (int)entryType), ("@desc", description), ("@dr", totalDr), ("@cr", totalCr),
            ("@drole", (int)discountRole), ("@isRev", reversalOfId.HasValue),
            ("@revOf", (object?)reversalOfId ?? DBNull.Value), ("@ts", TestTsUtc), ("@uid", actorId));

        tracker.Add(id);

        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            await ExecStandaloneAsync(conn,
                """
                INSERT INTO JournalEntryLines (Id, JournalEntryId, LineNumber, AccountId, AccountCodeSnapshot, AccountNameSnapshot, Debit, Credit)
                VALUES (@id, @jeId, @ln, @accId, @code, @name, @dr, @cr);
                """,
                ("@id", Guid.NewGuid()), ("@jeId", id), ("@ln", i + 1),
                ("@accId", l.AccountId), ("@code", l.Code), ("@name", l.Name),
                ("@dr", l.Debit), ("@cr", l.Credit));
        }

        return id;
    }

    private static async Task<int> QueryScalarIntAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<string> QueryScalarStringAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task<Guid> QueryScalarGuidAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return (Guid)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task ExecStandaloneAsync(SqlConnection conn, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.Add(new SqlParameter(name, value));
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
            cmd.Parameters.Add(new SqlParameter(name, value));
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private static (string Name, object Value)[] BuildGuidParams(IReadOnlyList<Guid> ids, out string names)
    {
        var arr = new (string, object)[ids.Count];
        var nameList = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            var n = $"@p{i}";
            nameList[i] = n;
            arr[i] = (n, ids[i]);
        }

        names = string.Join(", ", nameList);
        return arr;
    }
}
