using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class FinancialReportBuilderTests
{
    private static readonly DateOnly From = new(2026, 1, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private sealed class TestCoa
    {
        public Guid Assets { get; } = Guid.NewGuid();
        public Guid CurrentAssets { get; } = Guid.NewGuid();
        public Guid CashOnHand { get; } = Guid.NewGuid();
        public Guid CashSubDrawer { get; } = Guid.NewGuid();
        public Guid BankTransfer { get; } = Guid.NewGuid();
        public Guid VodafoneCash { get; } = Guid.NewGuid();
        public Guid AccountsReceivable { get; } = Guid.NewGuid();
        public Guid Inventory { get; } = Guid.NewGuid();
        public Guid SupplierCredits { get; } = Guid.NewGuid();
        public Guid FixedAssetsGroup { get; } = Guid.NewGuid();
        public Guid Equipment { get; } = Guid.NewGuid();

        public Guid Liabilities { get; } = Guid.NewGuid();
        public Guid CurrentLiabilities { get; } = Guid.NewGuid();
        public Guid AccountsPayable { get; } = Guid.NewGuid();
        public Guid CustomerCredit { get; } = Guid.NewGuid();
        public Guid LongTermLoan { get; } = Guid.NewGuid();

        public Guid Equity { get; } = Guid.NewGuid();
        public Guid OwnersCapital { get; } = Guid.NewGuid();
        public Guid RetainedEarnings { get; } = Guid.NewGuid();
        public Guid OpeningBalanceEquity { get; } = Guid.NewGuid();

        public Guid Revenue { get; } = Guid.NewGuid();
        public Guid SalesRevenue { get; } = Guid.NewGuid();
        public Guid SalesReturns { get; } = Guid.NewGuid();
        public Guid SalesDiscounts { get; } = Guid.NewGuid();
        public Guid OtherRevenue { get; } = Guid.NewGuid();

        public Guid Expenses { get; } = Guid.NewGuid();
        public Guid Cogs { get; } = Guid.NewGuid();
        public Guid PurchaseDiscounts { get; } = Guid.NewGuid();
        public Guid InventoryAdjustment { get; } = Guid.NewGuid();
        public Guid InventoryShortage { get; } = Guid.NewGuid();
        public Guid InventorySurplus { get; } = Guid.NewGuid();
        public Guid OperatingExpenses { get; } = Guid.NewGuid();
        public Guid RentExpense { get; } = Guid.NewGuid();
        public Guid UtilitiesExpense { get; } = Guid.NewGuid();
        public Guid ContraExpenseRebate { get; } = Guid.NewGuid();

        public List<FinancialReportAccountInput> Accounts { get; }
        public FinancialReportRoleMap Roles { get; }

        public TestCoa(bool includeCustomNonCurrent = false, bool includeCashSubAccount = false)
        {
            Accounts =
            [
                Acc(Assets, "1000", "Assets", "الأصول", AccountType.Asset, NormalBalance.Debit, false, null),
                Acc(CurrentAssets, "1100", "Current Assets", "الأصول المتداولة", AccountType.Asset, NormalBalance.Debit, false, Assets),
                Acc(CashOnHand, "1110", "Cash on Hand", "النقدية", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),
                Acc(BankTransfer, "1111", "Bank", "البنك", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),
                Acc(VodafoneCash, "1112", "Vodafone Cash", "فودافون كاش", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),
                Acc(AccountsReceivable, "1120", "Accounts Receivable", "العملاء", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),
                Acc(Inventory, "1130", "Inventory", "المخزون", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),
                Acc(SupplierCredits, "1140", "Supplier Credits", "أرصدة الموردين", AccountType.Asset, NormalBalance.Debit, true, CurrentAssets),

                Acc(Liabilities, "2000", "Liabilities", "الالتزامات", AccountType.Liability, NormalBalance.Credit, false, null),
                Acc(CurrentLiabilities, "2100", "Current Liabilities", "الالتزامات المتداولة", AccountType.Liability, NormalBalance.Credit, false, Liabilities),
                Acc(AccountsPayable, "2110", "Accounts Payable", "الموردون", AccountType.Liability, NormalBalance.Credit, true, CurrentLiabilities),
                Acc(CustomerCredit, "2120", "Customer Credit", "ائتمان العملاء", AccountType.Liability, NormalBalance.Credit, true, CurrentLiabilities),

                Acc(Equity, "3000", "Equity", "حقوق الملكية", AccountType.Equity, NormalBalance.Credit, false, null),
                Acc(OwnersCapital, "3100", "Owner's Capital", "رأس المال", AccountType.Equity, NormalBalance.Credit, true, Equity),
                Acc(RetainedEarnings, "3200", "Retained Earnings", "الأرباح المحتجزة", AccountType.Equity, NormalBalance.Credit, true, Equity),
                Acc(OpeningBalanceEquity, "3900", "Opening Balance Equity", "أرصدة افتتاحية", AccountType.Equity, NormalBalance.Credit, true, Equity),

                Acc(Revenue, "4000", "Revenue", "الإيرادات", AccountType.Revenue, NormalBalance.Credit, false, null),
                Acc(SalesRevenue, "4100", "Sales Revenue", "المبيعات", AccountType.Revenue, NormalBalance.Credit, true, Revenue),
                Acc(SalesReturns, "4110", "Sales Returns", "مردودات المبيعات", AccountType.Revenue, NormalBalance.Debit, true, Revenue),
                Acc(SalesDiscounts, "4120", "Sales Discounts", "خصومات المبيعات", AccountType.Revenue, NormalBalance.Debit, true, Revenue),

                Acc(Expenses, "5000", "Expenses", "المصروفات", AccountType.Expense, NormalBalance.Debit, false, null),
                Acc(Cogs, "5100", "COGS", "تكلفة المبيعات", AccountType.Expense, NormalBalance.Debit, true, Expenses),
                Acc(PurchaseDiscounts, "5110", "Purchase Discounts", "خصومات المشتريات", AccountType.Expense, NormalBalance.Credit, true, Expenses),
                Acc(InventoryAdjustment, "5200", "Inventory Adjustments", "تسويات المخزون", AccountType.Expense, NormalBalance.Debit, true, Expenses),
                Acc(InventoryShortage, "5210", "Inventory Shortage", "عجز المخزون", AccountType.Expense, NormalBalance.Debit, true, Expenses),
                Acc(InventorySurplus, "5220", "Inventory Surplus", "زيادة المخزون", AccountType.Expense, NormalBalance.Credit, true, Expenses),
                Acc(OperatingExpenses, "5300", "Operating Expenses", "المصروفات التشغيلية", AccountType.Expense, NormalBalance.Debit, false, Expenses),
                Acc(RentExpense, "5310", "Rent", "الإيجار", AccountType.Expense, NormalBalance.Debit, true, OperatingExpenses),
                Acc(UtilitiesExpense, "5320", "Utilities", "المرافق", AccountType.Expense, NormalBalance.Debit, true, OperatingExpenses),
                Acc(ContraExpenseRebate, "5390", "Expense Rebate", "خصم مصروف", AccountType.Expense, NormalBalance.Credit, true, OperatingExpenses)
            ];

            if (includeCashSubAccount)
            {
                Accounts.Add(Acc(CashSubDrawer, "1110-1", "POS Drawer 2", "درج 2", AccountType.Asset, NormalBalance.Debit, true, CashOnHand));
            }

            if (includeCustomNonCurrent)
            {
                Accounts.Add(Acc(FixedAssetsGroup, "1500", "Fixed Assets", "أصول ثابتة", AccountType.Asset, NormalBalance.Debit, false, Assets));
                Accounts.Add(Acc(Equipment, "1510", "Equipment", "معدات", AccountType.Asset, NormalBalance.Debit, true, FixedAssetsGroup));
                Accounts.Add(Acc(LongTermLoan, "2510", "Long-Term Loan", "قرض طويل الأجل", AccountType.Liability, NormalBalance.Credit, true, Liabilities));
                Accounts.Add(Acc(OtherRevenue, "4200", "Other Revenue", "إيرادات أخرى", AccountType.Revenue, NormalBalance.Credit, true, Revenue));
            }

            Roles = new FinancialReportRoleMap(
                CashOnHandAccountId: CashOnHand,
                BankTransferAccountId: BankTransfer,
                VodafoneCashAccountId: VodafoneCash,
                AccountsReceivableAccountId: AccountsReceivable,
                InventoryAccountId: Inventory,
                SupplierCreditReceivableAccountId: SupplierCredits,
                AccountsPayableAccountId: AccountsPayable,
                CustomerCreditLiabilityAccountId: CustomerCredit,
                OwnersCapitalAccountId: OwnersCapital,
                RetainedEarningsAccountId: RetainedEarnings,
                OpeningBalanceEquityAccountId: OpeningBalanceEquity,
                SalesRevenueAccountId: SalesRevenue,
                SalesReturnsAccountId: SalesReturns,
                SalesDiscountsAccountId: SalesDiscounts,
                CogsAccountId: Cogs,
                PurchaseDiscountsAccountId: PurchaseDiscounts,
                InventoryAdjustmentAccountId: InventoryAdjustment,
                InventoryShortageAccountId: InventoryShortage,
                InventorySurplusAccountId: InventorySurplus,
                CurrentAssetsGroupAccountId: CurrentAssets,
                CurrentLiabilitiesGroupAccountId: CurrentLiabilities);
        }

        private static FinancialReportAccountInput Acc(
            Guid id, string code, string en, string ar,
            AccountType type, NormalBalance normal, bool isPostable, Guid? parentId) =>
            new(id, code, en, ar, type, normal, isPostable, true, parentId);
    }

    [Fact]
    public void IncomeStatement_MatchesMultiStepRetailWorkedExampleAndContraExpense()
    {
        var coa = new TestCoa();
        var totals = new List<FinancialReportAccountTotalsInput>
        {
            new(coa.SalesRevenue, 0m, 1000m),
            new(coa.SalesReturns, 60m, 0m),
            new(coa.SalesDiscounts, 40m, 0m),
            new(coa.Cogs, 500m, 0m),
            new(coa.InventoryShortage, 50m, 0m),
            new(coa.InventoryAdjustment, 20m, 0m),
            new(coa.InventorySurplus, 0m, 10m),
            new(coa.RentExpense, 100m, 0m),
            new(coa.UtilitiesExpense, 40m, 0m),
            new(coa.ContraExpenseRebate, 0m, 15m)
        };

        var result = FinancialReportBuilder.BuildIncomeStatement(
            new IncomeStatementCriteria(From, To, IncludeZeroBalances: false),
            coa.Accounts,
            totals,
            coa.Roles,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(1000m, result.GrossSales);
        Assert.Equal(60m, result.SalesReturns);
        Assert.Equal(40m, result.SalesDiscounts);
        Assert.Equal(900m, result.NetSales);
        Assert.Equal(500m, result.TotalCogs);
        Assert.Equal(400m, result.GrossProfit);
        Assert.Equal(60m, result.NetInventoryAdjustments);
        Assert.Equal(340m, result.AdjustedGrossProfit);
        Assert.Equal(125m, result.TotalOperatingExpenses);
        Assert.Equal(215m, result.NetIncome);

        // 5110 clearing is zero and hidden by default.
        Assert.DoesNotContain(result.CogsLines, n => n.AccountId == coa.PurchaseDiscounts);
        // Operating expense hierarchy rolls up under 5300 without double counting.
        var opExGroup = Assert.Single(result.OperatingExpenseNodes, n => n.IsGroup);
        Assert.Equal(coa.OperatingExpenses, opExGroup.AccountId);
        Assert.Equal(125m, opExGroup.Amount);
        // Does not emit misleading partial 5000 Expenses header.
        Assert.DoesNotContain(result.OperatingExpenseNodes, n => n.AccountId == coa.Expenses);
    }

    [Fact]
    public void IncomeStatement_IncludeZeroBalancesShowsClearingAccountAndZeroLeaves()
    {
        var coa = new TestCoa();
        var result = FinancialReportBuilder.BuildIncomeStatement(
            new IncomeStatementCriteria(From, To, IncludeZeroBalances: true),
            coa.Accounts,
            [],
            coa.Roles,
            FinancialReportPeriodWarningDto.None);

        Assert.Contains(result.CogsLines, n => n.AccountId == coa.PurchaseDiscounts && n.Amount == 0m);
        Assert.Contains(result.RevenueLines, n => n.AccountId == coa.SalesRevenue && n.Amount == 0m);
        Assert.Equal(0m, result.NetIncome);
    }

    [Fact]
    public void BalanceSheet_WorkedExampleWithUnclosedEarningsAndOpeningBalanceEquityHint()
    {
        var coa = new TestCoa();
        var cumulative = new List<FinancialReportAccountTotalsInput>
        {
            new(coa.CashOnHand, 60000m, 0m),
            new(coa.AccountsReceivable, 14000m, 0m),
            new(coa.Inventory, 90000m, 0m),
            new(coa.AccountsPayable, 0m, 18000m),
            new(coa.CustomerCredit, 0m, 2000m),
            new(coa.OwnersCapital, 0m, 50000m),
            new(coa.RetainedEarnings, 0m, 6000m),
            new(coa.OpeningBalanceEquity, 0m, 74000m)
        };

        var bs = FinancialReportBuilder.BuildBalanceSheet(
            new BalanceSheetCriteria(To, IncludeZeroBalances: false),
            From,
            coa.Accounts,
            cumulative,
            priorYearsUnclosedEarnings: 10000m,
            currentYearEarnings: 4000m,
            coa.Roles,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(164000m, bs.TotalAssets);
        Assert.Equal(20000m, bs.TotalLiabilities);
        Assert.Equal(130000m, bs.PostedEquityAccountsTotal);
        Assert.Equal(10000m, bs.PriorYearsUnclosedEarnings);
        Assert.Equal(4000m, bs.CurrentYearEarnings);
        Assert.Equal(144000m, bs.TotalEquity);
        Assert.Equal(164000m, bs.TotalLiabilitiesAndEquity);
        Assert.True(bs.IsBalanced);
        Assert.Equal(0m, bs.BalanceDifference);
        Assert.True(bs.HasNonZeroOpeningBalanceEquity);
        Assert.Equal(74000m, bs.OpeningBalanceEquityAmount);

        // Zero double counting on group node 1100
        var currentAssetRoot = Assert.Single(bs.CurrentAssetNodes, n => n.IsGroup);
        Assert.Equal(coa.CurrentAssets, currentAssetRoot.AccountId);
        Assert.Equal(164000m, currentAssetRoot.Amount);
    }

    [Fact]
    public void BalanceSheet_ManualTransferToRetainedEarningsDoesNotDoubleCount()
    {
        var coa = new TestCoa();
        // Before transfer: Sales 6,000 -> Cash 6,000.
        // After manual closing JE: Dr Sales 6,000 / Cr Retained Earnings 6,000.
        var cumulative = new List<FinancialReportAccountTotalsInput>
        {
            new(coa.CashOnHand, 6000m, 0m),
            new(coa.SalesRevenue, 6000m, 6000m),
            new(coa.RetainedEarnings, 0m, 6000m)
        };

        var bs = FinancialReportBuilder.BuildBalanceSheet(
            new BalanceSheetCriteria(To, IncludeZeroBalances: false),
            From,
            coa.Accounts,
            cumulative,
            priorYearsUnclosedEarnings: 0m,
            currentYearEarnings: 0m,
            coa.Roles,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(6000m, bs.TotalAssets);
        Assert.Equal(6000m, bs.TotalEquity);
        Assert.True(bs.IsBalanced);
        Assert.Equal(0m, bs.BalanceDifference);
    }

    [Fact]
    public void BalanceSheet_CustomNonCurrentAccountsAppearInOtherSectionsWithoutDroppingOrDuplicatingRoot()
    {
        var coa = new TestCoa(includeCustomNonCurrent: true);
        var cumulative = new List<FinancialReportAccountTotalsInput>
        {
            new(coa.CashOnHand, 10000m, 0m),
            new(coa.Equipment, 25000m, 0m),
            new(coa.AccountsPayable, 0m, 5000m),
            new(coa.LongTermLoan, 0m, 20000m),
            new(coa.OwnersCapital, 0m, 10000m)
        };

        var bs = FinancialReportBuilder.BuildBalanceSheet(
            new BalanceSheetCriteria(To, IncludeZeroBalances: false),
            From,
            coa.Accounts,
            cumulative,
            priorYearsUnclosedEarnings: 0m,
            currentYearEarnings: 0m,
            coa.Roles,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(10000m, bs.CurrentAssetsTotal);
        Assert.Equal(25000m, bs.OtherAssetsTotal);
        Assert.Equal(35000m, bs.TotalAssets);
        Assert.Equal(5000m, bs.CurrentLiabilitiesTotal);
        Assert.Equal(20000m, bs.OtherLiabilitiesTotal);
        Assert.Equal(25000m, bs.TotalLiabilities);
        Assert.True(bs.IsBalanced);

        // Root 1000 / 2000 must not be duplicated inside Other sections.
        Assert.DoesNotContain(bs.OtherAssetNodes, n => n.AccountId == coa.Assets);
        Assert.DoesNotContain(bs.OtherLiabilityNodes, n => n.AccountId == coa.Liabilities);
        Assert.Contains(bs.OtherAssetNodes, n => n.AccountId == coa.FixedAssetsGroup && n.Amount == 25000m);
        Assert.Contains(bs.OtherAssetNodes, n => n.AccountId == coa.Equipment && n.Amount == 25000m);
        Assert.Contains(bs.OtherLiabilityNodes, n => n.AccountId == coa.LongTermLoan && n.Amount == 20000m);
    }

    [Fact]
    public void CashFlow_ReconcilesAllV1WorkflowsTransfersOpeningBalancesAndCashSubAccounts()
    {
        var coa = new TestCoa(includeCashSubAccount: true);
        var jeOpen = Guid.NewGuid();
        var jeCapitalCash = Guid.NewGuid();
        var jeCapitalNonCash = Guid.NewGuid();
        var jeSale = Guid.NewGuid();
        var jeInternalTransfer = Guid.NewGuid();
        var jeSupplierPay = Guid.NewGuid();

        var lines = new List<FinancialReportJournalLineInput>
        {
            // Opening balance JE inside period: cash 5,000, inventory 10,000, 3900 15,000
            Line(jeOpen, "JE-0001", new(2026, 1, 1), JournalEntryType.OpeningBalance, "Opening", coa.CashOnHand, 5000m, 0m),
            Line(jeOpen, "JE-0001", new(2026, 1, 1), JournalEntryType.OpeningBalance, "Opening", coa.Inventory, 10000m, 0m),
            Line(jeOpen, "JE-0001", new(2026, 1, 1), JournalEntryType.OpeningBalance, "Opening", coa.OpeningBalanceEquity, 0m, 15000m),

            // Cash-paired capital injection -> Financing +20,000
            Line(jeCapitalCash, "JE-0002", new(2026, 1, 5), JournalEntryType.Manual, "Capital Cash", coa.BankTransfer, 20000m, 0m),
            Line(jeCapitalCash, "JE-0002", new(2026, 1, 5), JournalEntryType.Manual, "Capital Cash", coa.OwnersCapital, 0m, 20000m),

            // Non-cash donated inventory -> Disclosed ONLY (not Financing, not Operating WC)
            Line(jeCapitalNonCash, "JE-0003", new(2026, 1, 6), JournalEntryType.Manual, "Donated Inv", coa.Inventory, 4000m, 0m),
            Line(jeCapitalNonCash, "JE-0003", new(2026, 1, 6), JournalEntryType.Manual, "Donated Inv", coa.OwnersCapital, 0m, 4000m),

            // Credit sale + COGS
            Line(jeSale, "JE-0004", new(2026, 1, 10), JournalEntryType.Automatic, "Sale", coa.AccountsReceivable, 1200m, 0m),
            Line(jeSale, "JE-0004", new(2026, 1, 10), JournalEntryType.Automatic, "Sale", coa.SalesRevenue, 0m, 1200m),
            Line(jeSale, "JE-0004", new(2026, 1, 10), JournalEntryType.Automatic, "Sale", coa.Cogs, 700m, 0m),
            Line(jeSale, "JE-0004", new(2026, 1, 10), JournalEntryType.Automatic, "Sale", coa.Inventory, 0m, 700m),

            // Internal transfer between cash & sub-account -> excluded (0 net effect)
            Line(jeInternalTransfer, "JE-0005", new(2026, 1, 12), JournalEntryType.Manual, "Drawer transfer", coa.CashSubDrawer, 1500m, 0m),
            Line(jeInternalTransfer, "JE-0005", new(2026, 1, 12), JournalEntryType.Manual, "Drawer transfer", coa.CashOnHand, 0m, 1500m),

            // Cash paid to supplier against AP
            Line(jeSupplierPay, "JE-0006", new(2026, 1, 15), JournalEntryType.Automatic, "Supplier Payment", coa.AccountsPayable, 3000m, 0m),
            Line(jeSupplierPay, "JE-0006", new(2026, 1, 15), JournalEntryType.Automatic, "Supplier Payment", coa.CashOnHand, 0m, 3000m)
        };

        // Actual cash movement: +5,000 (open) + 20,000 (capital) + 0 (transfer) - 3,000 (supplier) = 22,000
        var cf = FinancialReportBuilder.BuildCashFlowStatement(
            new CashFlowStatementCriteria(From, To),
            coa.Accounts,
            coa.Roles,
            openingCash: 0m,
            closingCash: 22000m,
            lines,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(5000m, cf.OpeningCashEstablished);
        Assert.Equal(1500m, cf.InternalCashTransferGrossTotal);
        Assert.Single(cf.NonCashDisclosures);
        Assert.Equal("JE-0003", cf.NonCashDisclosures[0].EntryNumber);
        Assert.Equal(20000m, cf.FinancingCashFlow);
        Assert.Equal(500m, cf.NetIncome);
        Assert.Equal(-3000m, cf.OperatingCashFlow);
        Assert.Equal(0m, cf.InvestingCashFlow);
        Assert.False(cf.HasUnclassifiedItems);
        Assert.Equal(22000m, cf.ActualNetCashChange);
        Assert.Equal(22000m, cf.ReconciledNetCashChange);
        Assert.Equal(0m, cf.ReconciliationVariance);
        Assert.True(cf.IsReconciled);
    }

    [Fact]
    public void CashFlow_CustomNonCurrentAssetPurchaseSurfacesInUnclassifiedWithZeroVariance()
    {
        var coa = new TestCoa(includeCustomNonCurrent: true);
        var je = Guid.NewGuid();
        var lines = new List<FinancialReportJournalLineInput>
        {
            Line(je, "JE-0010", new(2026, 3, 1), JournalEntryType.Manual, "Buy Equipment", coa.Equipment, 7500m, 0m),
            Line(je, "JE-0010", new(2026, 3, 1), JournalEntryType.Manual, "Buy Equipment", coa.BankTransfer, 0m, 7500m)
        };

        var cf = FinancialReportBuilder.BuildCashFlowStatement(
            new CashFlowStatementCriteria(From, To),
            coa.Accounts,
            coa.Roles,
            openingCash: 10000m,
            closingCash: 2500m,
            lines,
            FinancialReportPeriodWarningDto.None);

        Assert.True(cf.HasUnclassifiedItems);
        var item = Assert.Single(cf.UnclassifiedItems);
        Assert.Equal(coa.Equipment, item.AccountId);
        Assert.Equal(je, item.JournalEntryId);
        Assert.Equal(-7500m, item.Amount);
        Assert.Equal(0m, cf.InvestingCashFlow);
        Assert.Equal(-7500m, cf.UnclassifiedCashFlow);
        Assert.Equal(0m, cf.ReconciliationVariance);
        Assert.True(cf.IsReconciled);
    }

    [Fact]
    public void CashFlow_NonCashClosingEntryToRetainedEarningsReconcilesWithZeroVariance()
    {
        var coa = new TestCoa();
        var jeSale = Guid.NewGuid();
        var jeClose = Guid.NewGuid();
        var lines = new List<FinancialReportJournalLineInput>
        {
            Line(jeSale, "JE-0020", new(2026, 6, 1), JournalEntryType.Automatic, "Cash Sale", coa.CashOnHand, 1000m, 0m),
            Line(jeSale, "JE-0020", new(2026, 6, 1), JournalEntryType.Automatic, "Cash Sale", coa.SalesRevenue, 0m, 1000m),
            Line(jeClose, "JE-0021", new(2026, 12, 31), JournalEntryType.Manual, "Manual Close", coa.SalesRevenue, 1000m, 0m),
            Line(jeClose, "JE-0021", new(2026, 12, 31), JournalEntryType.Manual, "Manual Close", coa.RetainedEarnings, 0m, 1000m)
        };

        var cf = FinancialReportBuilder.BuildCashFlowStatement(
            new CashFlowStatementCriteria(From, To),
            coa.Accounts,
            coa.Roles,
            openingCash: 0m,
            closingCash: 1000m,
            lines,
            FinancialReportPeriodWarningDto.None);

        Assert.Equal(0m, cf.NetIncome);
        Assert.Equal(1000m, cf.OperatingCashFlow);
        Assert.Equal(0m, cf.FinancingCashFlow);
        Assert.Single(cf.NonCashDisclosures);
        Assert.Equal(0m, cf.ReconciliationVariance);
        Assert.True(cf.IsReconciled);
    }

    private static FinancialReportJournalLineInput Line(
        Guid jeId, string num, DateOnly date, JournalEntryType type, string desc,
        Guid accountId, decimal dr, decimal cr) =>
        new(jeId, num, date, type, desc, accountId, dr, cr);
}
