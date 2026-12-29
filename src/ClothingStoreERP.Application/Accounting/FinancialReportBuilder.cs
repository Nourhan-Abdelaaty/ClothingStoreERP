using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Accounting;

/// <summary>
/// Pure, persistence-independent calculator for Phase 10 GL-only financial reports.
/// Contains zero EF Core references and zero hardcoded GL account codes.
/// All account roles are resolved dynamically via <see cref="FinancialReportRoleMap"/>.
/// </summary>
public static class FinancialReportBuilder
{
    public static HashSet<Guid> GetSubtreeAccountIds(
        IReadOnlyList<FinancialReportAccountInput> accounts,
        params Guid?[] rootAccountIds)
    {
        ArgumentNullException.ThrowIfNull(accounts);

        var childrenByParent = BuildChildrenIndex(accounts);
        var result = new HashSet<Guid>();
        var stack = new Stack<Guid>();

        foreach (var rootId in rootAccountIds)
        {
            if (rootId.HasValue && rootId.Value != Guid.Empty && result.Add(rootId.Value))
            {
                stack.Push(rootId.Value);
            }
        }

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!childrenByParent.TryGetValue(current, out var children))
            {
                continue;
            }

            foreach (var child in children)
            {
                if (result.Add(child.Id))
                {
                    stack.Push(child.Id);
                }
            }
        }

        return result;
    }

    public static HashSet<Guid> ResolveCashScopeAccountIds(
        IReadOnlyList<FinancialReportAccountInput> accounts,
        FinancialReportRoleMap roles)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(roles);

        return GetSubtreeAccountIds(
            accounts,
            roles.CashOnHandAccountId,
            roles.BankTransferAccountId,
            roles.VodafoneCashAccountId);
    }

    public static IncomeStatementResult BuildIncomeStatement(
        IncomeStatementCriteria criteria,
        IReadOnlyList<FinancialReportAccountInput> accounts,
        IReadOnlyList<FinancialReportAccountTotalsInput> periodTotalsExcludingOpeningBalance,
        FinancialReportRoleMap roles,
        FinancialReportPeriodWarningDto periodWarning)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(periodTotalsExcludingOpeningBalance);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(periodWarning);

        var totalsMap = ToTotalsDictionary(periodTotalsExcludingOpeningBalance);

        var salesRevenueIds = GetSubtreeAccountIds(accounts, roles.SalesRevenueAccountId);
        var salesReturnsIds = GetSubtreeAccountIds(accounts, roles.SalesReturnsAccountId);
        var salesDiscountsIds = GetSubtreeAccountIds(accounts, roles.SalesDiscountsAccountId);
        var cogsIds = GetSubtreeAccountIds(accounts, roles.CogsAccountId);
        var purchaseDiscountsIds = GetSubtreeAccountIds(accounts, roles.PurchaseDiscountsAccountId);
        var inventoryAdjIds = GetSubtreeAccountIds(accounts, roles.InventoryAdjustmentAccountId);
        var inventoryShortageIds = GetSubtreeAccountIds(accounts, roles.InventoryShortageAccountId);
        var inventorySurplusIds = GetSubtreeAccountIds(accounts, roles.InventorySurplusAccountId);

        var revenueLeaves = accounts
            .Where(a => a.IsPostable && a.AccountType == AccountType.Revenue)
            .OrderBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var expenseLeaves = accounts
            .Where(a => a.IsPostable && a.AccountType == AccountType.Expense)
            .OrderBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var revenueLines = new List<FinancialStatementNodeDto>();
        decimal grossSales = 0m;
        decimal salesReturns = 0m;
        decimal salesDiscounts = 0m;
        decimal otherRevenue = 0m;

        foreach (var leaf in revenueLeaves)
        {
            var (dr, cr) = GetTotals(totalsMap, leaf.Id);
            decimal displayAmount;

            if (salesReturnsIds.Contains(leaf.Id))
            {
                var positiveReturn = MoneyValidation.Round2(dr - cr);
                salesReturns += positiveReturn;
                displayAmount = -positiveReturn;
            }
            else if (salesDiscountsIds.Contains(leaf.Id))
            {
                var positiveDiscount = MoneyValidation.Round2(dr - cr);
                salesDiscounts += positiveDiscount;
                displayAmount = -positiveDiscount;
            }
            else if (salesRevenueIds.Contains(leaf.Id))
            {
                var amt = MoneyValidation.Round2(cr - dr);
                grossSales += amt;
                displayAmount = amt;
            }
            else
            {
                var amt = MoneyValidation.Round2(cr - dr);
                otherRevenue += amt;
                displayAmount = amt;
            }

            if (criteria.IncludeZeroBalances || displayAmount != 0m)
            {
                revenueLines.Add(CreateLeafNode(leaf, displayAmount));
            }
        }

        grossSales = MoneyValidation.Round2(grossSales);
        salesReturns = MoneyValidation.Round2(salesReturns);
        salesDiscounts = MoneyValidation.Round2(salesDiscounts);
        otherRevenue = MoneyValidation.Round2(otherRevenue);
        var netSales = MoneyValidation.Round2(grossSales - salesReturns - salesDiscounts + otherRevenue);

        var cogsLines = new List<FinancialStatementNodeDto>();
        decimal cogs = 0m;
        decimal purchaseDiscountsClearing = 0m;

        foreach (var leaf in expenseLeaves)
        {
            var (dr, cr) = GetTotals(totalsMap, leaf.Id);

            if (cogsIds.Contains(leaf.Id))
            {
                var amt = MoneyValidation.Round2(dr - cr);
                cogs += amt;
                if (criteria.IncludeZeroBalances || amt != 0m)
                {
                    cogsLines.Add(CreateLeafNode(leaf, amt));
                }
            }
            else if (purchaseDiscountsIds.Contains(leaf.Id))
            {
                var clearingCredit = MoneyValidation.Round2(cr - dr);
                purchaseDiscountsClearing += clearingCredit;
                var displayAmount = -clearingCredit;
                if (criteria.IncludeZeroBalances || displayAmount != 0m)
                {
                    cogsLines.Add(CreateLeafNode(leaf, displayAmount));
                }
            }
        }

        cogs = MoneyValidation.Round2(cogs);
        purchaseDiscountsClearing = MoneyValidation.Round2(purchaseDiscountsClearing);
        var totalCogs = MoneyValidation.Round2(cogs - purchaseDiscountsClearing);
        var grossProfit = MoneyValidation.Round2(netSales - totalCogs);

        var invAdjLines = new List<FinancialStatementNodeDto>();
        decimal inventoryWriteOffs = 0m;
        decimal inventoryShortage = 0m;
        decimal inventorySurplusGain = 0m;

        foreach (var leaf in expenseLeaves)
        {
            var (dr, cr) = GetTotals(totalsMap, leaf.Id);

            if (inventoryAdjIds.Contains(leaf.Id))
            {
                var amt = MoneyValidation.Round2(dr - cr);
                inventoryWriteOffs += amt;
                if (criteria.IncludeZeroBalances || amt != 0m)
                {
                    invAdjLines.Add(CreateLeafNode(leaf, amt));
                }
            }
            else if (inventoryShortageIds.Contains(leaf.Id))
            {
                var amt = MoneyValidation.Round2(dr - cr);
                inventoryShortage += amt;
                if (criteria.IncludeZeroBalances || amt != 0m)
                {
                    invAdjLines.Add(CreateLeafNode(leaf, amt));
                }
            }
            else if (inventorySurplusIds.Contains(leaf.Id))
            {
                var surplus = MoneyValidation.Round2(cr - dr);
                inventorySurplusGain += surplus;
                var displayAmount = -surplus;
                if (criteria.IncludeZeroBalances || displayAmount != 0m)
                {
                    invAdjLines.Add(CreateLeafNode(leaf, displayAmount));
                }
            }
        }

        inventoryWriteOffs = MoneyValidation.Round2(inventoryWriteOffs);
        inventoryShortage = MoneyValidation.Round2(inventoryShortage);
        inventorySurplusGain = MoneyValidation.Round2(inventorySurplusGain);
        var netInventoryAdjustments = MoneyValidation.Round2(inventoryWriteOffs + inventoryShortage - inventorySurplusGain);
        var adjustedGrossProfit = MoneyValidation.Round2(grossProfit - netInventoryAdjustments);

        var operatingLeafAmounts = new Dictionary<Guid, decimal>();
        foreach (var leaf in expenseLeaves)
        {
            if (cogsIds.Contains(leaf.Id)
                || purchaseDiscountsIds.Contains(leaf.Id)
                || inventoryAdjIds.Contains(leaf.Id)
                || inventoryShortageIds.Contains(leaf.Id)
                || inventorySurplusIds.Contains(leaf.Id))
            {
                continue;
            }

            var (dr, cr) = GetTotals(totalsMap, leaf.Id);
            operatingLeafAmounts[leaf.Id] = MoneyValidation.Round2(dr - cr);
        }

        var operatingNodes = BuildHierarchyNodesForLeaves(
            accounts,
            operatingLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: null,
            excludedAncestorIds: GetSharedAncestorIds(accounts, roles.CogsAccountId));

        var totalOperatingExpenses = MoneyValidation.Round2(operatingLeafAmounts.Values.Sum());
        var netIncome = MoneyValidation.Round2(adjustedGrossProfit - totalOperatingExpenses);

        return new IncomeStatementResult(
            criteria.FromDate,
            criteria.ToDate,
            criteria.IncludeZeroBalances,
            revenueLines,
            grossSales,
            salesReturns,
            salesDiscounts,
            otherRevenue,
            netSales,
            cogsLines,
            cogs,
            purchaseDiscountsClearing,
            totalCogs,
            grossProfit,
            invAdjLines,
            inventoryWriteOffs,
            inventoryShortage,
            inventorySurplusGain,
            netInventoryAdjustments,
            adjustedGrossProfit,
            operatingNodes,
            totalOperatingExpenses,
            netIncome,
            periodWarning);
    }

    public static BalanceSheetResult BuildBalanceSheet(
        BalanceSheetCriteria criteria,
        DateOnly drillDownFromDate,
        IReadOnlyList<FinancialReportAccountInput> accounts,
        IReadOnlyList<FinancialReportAccountTotalsInput> cumulativeTotals,
        decimal priorYearsUnclosedEarnings,
        decimal currentYearEarnings,
        FinancialReportRoleMap roles,
        FinancialReportPeriodWarningDto periodWarning)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(cumulativeTotals);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(periodWarning);

        var totalsMap = ToTotalsDictionary(cumulativeTotals);

        var currentAssetSubtree = roles.CurrentAssetsGroupAccountId.HasValue
            ? GetSubtreeAccountIds(accounts, roles.CurrentAssetsGroupAccountId)
            : [];
        var currentLiabilitySubtree = roles.CurrentLiabilitiesGroupAccountId.HasValue
            ? GetSubtreeAccountIds(accounts, roles.CurrentLiabilitiesGroupAccountId)
            : [];
        var openingBalanceEquityIds = GetSubtreeAccountIds(accounts, roles.OpeningBalanceEquityAccountId);

        var currentAssetLeafAmounts = new Dictionary<Guid, decimal>();
        var otherAssetLeafAmounts = new Dictionary<Guid, decimal>();
        var currentLiabilityLeafAmounts = new Dictionary<Guid, decimal>();
        var otherLiabilityLeafAmounts = new Dictionary<Guid, decimal>();
        var equityLeafAmounts = new Dictionary<Guid, decimal>();

        decimal openingBalanceEquityAmount = 0m;

        foreach (var leaf in accounts.Where(a => a.IsPostable))
        {
            var (dr, cr) = GetTotals(totalsMap, leaf.Id);

            switch (leaf.AccountType)
            {
                case AccountType.Asset:
                {
                    var balance = MoneyValidation.Round2(dr - cr);
                    if (currentAssetSubtree.Count == 0 || currentAssetSubtree.Contains(leaf.Id))
                    {
                        currentAssetLeafAmounts[leaf.Id] = balance;
                    }
                    else
                    {
                        otherAssetLeafAmounts[leaf.Id] = balance;
                    }
                    break;
                }
                case AccountType.Liability:
                {
                    var balance = MoneyValidation.Round2(cr - dr);
                    if (currentLiabilitySubtree.Count == 0 || currentLiabilitySubtree.Contains(leaf.Id))
                    {
                        currentLiabilityLeafAmounts[leaf.Id] = balance;
                    }
                    else
                    {
                        otherLiabilityLeafAmounts[leaf.Id] = balance;
                    }
                    break;
                }
                case AccountType.Equity:
                {
                    var balance = MoneyValidation.Round2(cr - dr);
                    equityLeafAmounts[leaf.Id] = balance;
                    if (openingBalanceEquityIds.Contains(leaf.Id))
                    {
                        openingBalanceEquityAmount += balance;
                    }
                    break;
                }
            }
        }

        var currentAssetNodes = BuildHierarchyNodesForLeaves(
            accounts,
            currentAssetLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: roles.CurrentAssetsGroupAccountId);

        var otherAssetNodes = BuildHierarchyNodesForLeaves(
            accounts,
            otherAssetLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: null,
            excludedAncestorIds: GetSharedAncestorIds(accounts, roles.CurrentAssetsGroupAccountId));

        var currentLiabilityNodes = BuildHierarchyNodesForLeaves(
            accounts,
            currentLiabilityLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: roles.CurrentLiabilitiesGroupAccountId);

        var otherLiabilityNodes = BuildHierarchyNodesForLeaves(
            accounts,
            otherLiabilityLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: null,
            excludedAncestorIds: GetSharedAncestorIds(accounts, roles.CurrentLiabilitiesGroupAccountId));

        var equityNodes = BuildHierarchyNodesForLeaves(
            accounts,
            equityLeafAmounts,
            criteria.IncludeZeroBalances,
            stopAtRootGroupId: null);

        var currentAssetsTotal = MoneyValidation.Round2(currentAssetLeafAmounts.Values.Sum());
        var otherAssetsTotal = MoneyValidation.Round2(otherAssetLeafAmounts.Values.Sum());
        var totalAssets = MoneyValidation.Round2(currentAssetsTotal + otherAssetsTotal);

        var currentLiabilitiesTotal = MoneyValidation.Round2(currentLiabilityLeafAmounts.Values.Sum());
        var otherLiabilitiesTotal = MoneyValidation.Round2(otherLiabilityLeafAmounts.Values.Sum());
        var totalLiabilities = MoneyValidation.Round2(currentLiabilitiesTotal + otherLiabilitiesTotal);

        var postedEquityAccountsTotal = MoneyValidation.Round2(equityLeafAmounts.Values.Sum());
        openingBalanceEquityAmount = MoneyValidation.Round2(openingBalanceEquityAmount);
        priorYearsUnclosedEarnings = MoneyValidation.Round2(priorYearsUnclosedEarnings);
        currentYearEarnings = MoneyValidation.Round2(currentYearEarnings);

        var totalEquity = MoneyValidation.Round2(
            postedEquityAccountsTotal + priorYearsUnclosedEarnings + currentYearEarnings);
        var totalLiabilitiesAndEquity = MoneyValidation.Round2(totalLiabilities + totalEquity);
        var balanceDifference = MoneyValidation.Round2(totalAssets - totalLiabilitiesAndEquity);

        return new BalanceSheetResult(
            criteria.AsOfDate,
            drillDownFromDate,
            criteria.IncludeZeroBalances,
            currentAssetNodes,
            currentAssetsTotal,
            otherAssetNodes,
            otherAssetsTotal,
            totalAssets,
            currentLiabilityNodes,
            currentLiabilitiesTotal,
            otherLiabilityNodes,
            otherLiabilitiesTotal,
            totalLiabilities,
            equityNodes,
            postedEquityAccountsTotal,
            openingBalanceEquityAmount,
            openingBalanceEquityAmount != 0m,
            priorYearsUnclosedEarnings,
            currentYearEarnings,
            totalEquity,
            totalLiabilitiesAndEquity,
            balanceDifference,
            balanceDifference == 0m,
            periodWarning);
    }

    public static CashFlowStatementResult BuildCashFlowStatement(
        CashFlowStatementCriteria criteria,
        IReadOnlyList<FinancialReportAccountInput> accounts,
        FinancialReportRoleMap roles,
        decimal openingCash,
        decimal closingCash,
        IReadOnlyList<FinancialReportJournalLineInput> periodLines,
        FinancialReportPeriodWarningDto periodWarning)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(periodLines);
        ArgumentNullException.ThrowIfNull(periodWarning);

        var accountById = accounts.ToDictionary(a => a.Id);

        var cashScopeIds = ResolveCashScopeAccountIds(accounts, roles);
        var arIds = GetSubtreeAccountIds(accounts, roles.AccountsReceivableAccountId);
        var inventoryIds = GetSubtreeAccountIds(accounts, roles.InventoryAccountId);
        var supplierCreditIds = GetSubtreeAccountIds(accounts, roles.SupplierCreditReceivableAccountId);
        var apIds = GetSubtreeAccountIds(accounts, roles.AccountsPayableAccountId);
        var customerCreditIds = GetSubtreeAccountIds(accounts, roles.CustomerCreditLiabilityAccountId);
        var ownersCapitalIds = GetSubtreeAccountIds(accounts, roles.OwnersCapitalAccountId);
        var equityIds = accounts
            .Where(a => a.AccountType == AccountType.Equity)
            .Select(a => a.Id)
            .ToHashSet();

        decimal openingCashEstablished = 0m;
        decimal internalCashTransferGrossTotal = 0m;
        decimal netIncome = 0m;
        decimal nonCashEquityClosingOffset = 0m;

        decimal wcAr = 0m;
        decimal wcInventory = 0m;
        decimal wcSupplierCredits = 0m;
        decimal wcAp = 0m;
        decimal wcCustomerCredit = 0m;
        decimal ownersCapitalCash = 0m;

        var unclassifiedItems = new List<CashFlowLineItemDto>();
        var nonCashDisclosures = new List<CashFlowNonCashDisclosureDto>();

        var journalGroups = periodLines
            .GroupBy(l => l.JournalEntryId)
            .OrderBy(g => g.First().EntryDate)
            .ThenBy(g => g.First().EntryNumber, StringComparer.OrdinalIgnoreCase);

        foreach (var group in journalGroups)
        {
            var jeLines = group.ToList();
            var header = jeLines[0];

            // Rule 1: OpeningBalance entries are excluded from Operating/Investing/Financing.
            // Any cash-scope line inside [FromDate, ToDate] appears explicitly as OpeningCashEstablished.
            if (header.EntryType == JournalEntryType.OpeningBalance)
            {
                foreach (var line in jeLines)
                {
                    if (cashScopeIds.Contains(line.AccountId))
                    {
                        openingCashEstablished += line.Debit - line.Credit;
                    }
                }

                continue;
            }

            // Rule 1b: System year-end Closing entries transfer P&L into Retained Earnings without affecting cash or operating income.
            if (header.EntryType == JournalEntryType.Closing)
            {
                continue;
            }

            // Compute exact Net Income across all non-OpeningBalance posted entries (matches IS).
            decimal jeNetIncomeEffect = 0m;
            foreach (var line in jeLines)
            {
                if (!accountById.TryGetValue(line.AccountId, out var acc))
                {
                    continue;
                }

                if (acc.AccountType == AccountType.Revenue)
                {
                    jeNetIncomeEffect += line.Credit - line.Debit;
                }
                else if (acc.AccountType == AccountType.Expense)
                {
                    jeNetIncomeEffect -= line.Debit - line.Credit;
                }
            }

            netIncome += jeNetIncomeEffect;

            var touchesCash = jeLines.Any(l => cashScopeIds.Contains(l.AccountId));
            var allCash = jeLines.All(l => cashScopeIds.Contains(l.AccountId));

            // Rule 2: Internal cash-to-cash transfers are excluded from net cash flow.
            if (allCash)
            {
                internalCashTransferGrossTotal += jeLines.Sum(l => l.Debit);
                continue;
            }

            var touchesEquity = jeLines.Any(l => equityIds.Contains(l.AccountId));

            // Rule 3: Non-cash Equity JEs (zero cash-scope lines) are excluded from WC & Financing
            // and disclosed separately. If they touched Revenue/Expense (e.g., manual closing JE),
            // offset their non-cash Net Income effect inside Operating so variance remains 0.00.
            if (!touchesCash && touchesEquity)
            {
                nonCashDisclosures.Add(new CashFlowNonCashDisclosureDto(
                    header.JournalEntryId,
                    header.EntryNumber,
                    header.EntryDate,
                    header.EntryDescription,
                    MoneyValidation.Round2(jeLines.Sum(l => l.Debit))));

                if (jeNetIncomeEffect != 0m)
                {
                    nonCashEquityClosingOffset -= jeNetIncomeEffect;
                }

                continue;
            }

            // Rule 4: Partition every remaining non-cash, non-P&L line deterministically.
            foreach (var line in jeLines)
            {
                if (cashScopeIds.Contains(line.AccountId))
                {
                    continue;
                }

                accountById.TryGetValue(line.AccountId, out var acc);
                if (acc is not null && (acc.AccountType == AccountType.Revenue || acc.AccountType == AccountType.Expense))
                {
                    continue;
                }

                var cashEffect = line.Credit - line.Debit;
                if (cashEffect == 0m)
                {
                    continue;
                }

                if (arIds.Contains(line.AccountId))
                {
                    wcAr += cashEffect;
                }
                else if (inventoryIds.Contains(line.AccountId))
                {
                    wcInventory += cashEffect;
                }
                else if (supplierCreditIds.Contains(line.AccountId))
                {
                    wcSupplierCredits += cashEffect;
                }
                else if (apIds.Contains(line.AccountId))
                {
                    wcAp += cashEffect;
                }
                else if (customerCreditIds.Contains(line.AccountId))
                {
                    wcCustomerCredit += cashEffect;
                }
                else if (touchesCash && ownersCapitalIds.Contains(line.AccountId))
                {
                    ownersCapitalCash += cashEffect;
                }
                else
                {
                    unclassifiedItems.Add(new CashFlowLineItemDto(
                        "Unclassified",
                        acc?.NameEn,
                        acc?.NameAr,
                        line.AccountId,
                        acc?.Code,
                        header.JournalEntryId,
                        header.EntryNumber,
                        header.EntryDate,
                        MoneyValidation.Round2(cashEffect)));
                }
            }
        }

        openingCash = MoneyValidation.Round2(openingCash);
        closingCash = MoneyValidation.Round2(closingCash);
        openingCashEstablished = MoneyValidation.Round2(openingCashEstablished);
        internalCashTransferGrossTotal = MoneyValidation.Round2(internalCashTransferGrossTotal);
        netIncome = MoneyValidation.Round2(netIncome);
        nonCashEquityClosingOffset = MoneyValidation.Round2(nonCashEquityClosingOffset);

        wcAr = MoneyValidation.Round2(wcAr);
        wcInventory = MoneyValidation.Round2(wcInventory);
        wcSupplierCredits = MoneyValidation.Round2(wcSupplierCredits);
        wcAp = MoneyValidation.Round2(wcAp);
        wcCustomerCredit = MoneyValidation.Round2(wcCustomerCredit);
        ownersCapitalCash = MoneyValidation.Round2(ownersCapitalCash);

        var operatingActivities = new List<CashFlowLineItemDto>();
        AddIfNonZero(operatingActivities, "NonCashEquityClosingAdjustment", nonCashEquityClosingOffset);
        AddIfNonZero(operatingActivities, "WorkingCapital_AccountsReceivable", wcAr);
        AddIfNonZero(operatingActivities, "WorkingCapital_Inventory", wcInventory);
        AddIfNonZero(operatingActivities, "WorkingCapital_SupplierCredits", wcSupplierCredits);
        AddIfNonZero(operatingActivities, "WorkingCapital_AccountsPayable", wcAp);
        AddIfNonZero(operatingActivities, "WorkingCapital_CustomerCreditLiability", wcCustomerCredit);

        var financingActivities = new List<CashFlowLineItemDto>();
        AddIfNonZero(financingActivities, "Financing_OwnersCapital", ownersCapitalCash);

        var investingActivities = new List<CashFlowLineItemDto>();

        var operatingCashFlow = MoneyValidation.Round2(netIncome + operatingActivities.Sum(x => x.Amount));
        var investingCashFlow = MoneyValidation.Round2(investingActivities.Sum(x => x.Amount));
        var financingCashFlow = MoneyValidation.Round2(financingActivities.Sum(x => x.Amount));
        var unclassifiedCashFlow = MoneyValidation.Round2(unclassifiedItems.Sum(x => x.Amount));

        var actualNetCashChange = MoneyValidation.Round2(closingCash - openingCash);
        var reconciledNetCashChange = MoneyValidation.Round2(
            openingCashEstablished + operatingCashFlow + investingCashFlow + financingCashFlow + unclassifiedCashFlow);
        var reconciliationVariance = MoneyValidation.Round2(actualNetCashChange - reconciledNetCashChange);

        return new CashFlowStatementResult(
            criteria.FromDate,
            criteria.ToDate,
            openingCash,
            openingCashEstablished,
            netIncome,
            operatingActivities,
            operatingCashFlow,
            investingActivities,
            investingCashFlow,
            financingActivities,
            financingCashFlow,
            unclassifiedItems,
            unclassifiedCashFlow,
            unclassifiedItems.Count > 0,
            nonCashDisclosures,
            internalCashTransferGrossTotal,
            closingCash,
            actualNetCashChange,
            reconciledNetCashChange,
            reconciliationVariance,
            reconciliationVariance == 0m,
            periodWarning);
    }

    private static void AddIfNonZero(List<CashFlowLineItemDto> items, string lineKey, decimal amount)
    {
        if (amount != 0m)
        {
            items.Add(new CashFlowLineItemDto(lineKey, null, null, null, null, null, null, null, amount));
        }
    }

    private static FinancialStatementNodeDto CreateLeafNode(FinancialReportAccountInput account, decimal amount, int depth = 0) =>
        new(
            account.Id,
            account.Code,
            account.NameEn,
            account.NameAr,
            account.ParentAccountId,
            depth,
            IsGroup: false,
            IsPostable: true,
            Amount: amount,
            DrillDownUrlEligible: true);

    private static Dictionary<Guid, List<FinancialReportAccountInput>> BuildChildrenIndex(
        IReadOnlyList<FinancialReportAccountInput> accounts)
    {
        var index = new Dictionary<Guid, List<FinancialReportAccountInput>>();
        foreach (var account in accounts)
        {
            if (!account.ParentAccountId.HasValue)
            {
                continue;
            }

            if (!index.TryGetValue(account.ParentAccountId.Value, out var list))
            {
                list = [];
                index[account.ParentAccountId.Value] = list;
            }

            list.Add(account);
        }

        foreach (var list in index.Values)
        {
            list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Code, b.Code));
        }

        return index;
    }

    private static HashSet<Guid> GetSharedAncestorIds(
        IReadOnlyList<FinancialReportAccountInput> accounts,
        Guid? groupAccountId)
    {
        var result = new HashSet<Guid>();
        if (!groupAccountId.HasValue)
        {
            return result;
        }

        var byId = accounts.ToDictionary(a => a.Id);
        var current = groupAccountId.Value;
        while (byId.TryGetValue(current, out var acc) && acc.ParentAccountId.HasValue)
        {
            if (!result.Add(acc.ParentAccountId.Value))
            {
                break;
            }

            current = acc.ParentAccountId.Value;
        }

        return result;
    }

    /// <summary>
    /// Builds an ordered, depth-indented list of group and postable leaf nodes using bottom-up rollup.
    /// Guarantees zero double counting: group amounts are always the sum of their direct child nodes,
    /// and grand totals sum leaf amounts once.
    /// </summary>
    private static List<FinancialStatementNodeDto> BuildHierarchyNodesForLeaves(
        IReadOnlyList<FinancialReportAccountInput> allAccounts,
        Dictionary<Guid, decimal> leafAmounts,
        bool includeZeroBalances,
        Guid? stopAtRootGroupId,
        HashSet<Guid>? excludedAncestorIds = null)
    {
        if (leafAmounts.Count == 0)
        {
            return [];
        }

        var byId = allAccounts.ToDictionary(a => a.Id);
        var includedIds = new HashSet<Guid>();

        foreach (var (leafId, amount) in leafAmounts)
        {
            if (!includeZeroBalances && amount == 0m)
            {
                continue;
            }

            if (!byId.TryGetValue(leafId, out var leaf))
            {
                continue;
            }

            includedIds.Add(leaf.Id);

            var current = leaf;
            var guard = 0;
            while (current.ParentAccountId.HasValue && guard++ < 64)
            {
                if (stopAtRootGroupId.HasValue && current.Id == stopAtRootGroupId.Value)
                {
                    break;
                }

                var parentId = current.ParentAccountId.Value;
                if (excludedAncestorIds is not null && excludedAncestorIds.Contains(parentId))
                {
                    break;
                }

                if (!byId.TryGetValue(parentId, out var parent))
                {
                    break;
                }

                includedIds.Add(parent.Id);
                current = parent;

                if (stopAtRootGroupId.HasValue && current.Id == stopAtRootGroupId.Value)
                {
                    break;
                }
            }
        }

        if (includedIds.Count == 0)
        {
            return [];
        }

        var childrenByParent = new Dictionary<Guid, List<FinancialReportAccountInput>>();
        var roots = new List<FinancialReportAccountInput>();

        foreach (var id in includedIds)
        {
            var acc = byId[id];
            if (acc.ParentAccountId.HasValue && includedIds.Contains(acc.ParentAccountId.Value))
            {
                if (!childrenByParent.TryGetValue(acc.ParentAccountId.Value, out var list))
                {
                    list = [];
                    childrenByParent[acc.ParentAccountId.Value] = list;
                }

                list.Add(acc);
            }
            else
            {
                roots.Add(acc);
            }
        }

        roots.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Code, b.Code));
        foreach (var list in childrenByParent.Values)
        {
            list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Code, b.Code));
        }

        var output = new List<FinancialStatementNodeDto>();
        foreach (var root in roots)
        {
            AppendNodeRecursive(root, 0, leafAmounts, childrenByParent, output);
        }

        return output;
    }

    private static decimal AppendNodeRecursive(
        FinancialReportAccountInput node,
        int depth,
        Dictionary<Guid, decimal> leafAmounts,
        Dictionary<Guid, List<FinancialReportAccountInput>> childrenByParent,
        List<FinancialStatementNodeDto> output)
    {
        if (node.IsPostable)
        {
            var amount = leafAmounts.TryGetValue(node.Id, out var val) ? val : 0m;
            output.Add(CreateLeafNode(node, amount, depth));
            return amount;
        }

        var placeholderIndex = output.Count;
        output.Add(new FinancialStatementNodeDto(
            node.Id,
            node.Code,
            node.NameEn,
            node.NameAr,
            node.ParentAccountId,
            depth,
            IsGroup: true,
            IsPostable: false,
            Amount: 0m,
            DrillDownUrlEligible: false));

        decimal subtotal = 0m;
        if (childrenByParent.TryGetValue(node.Id, out var children))
        {
            foreach (var child in children)
            {
                subtotal += AppendNodeRecursive(child, depth + 1, leafAmounts, childrenByParent, output);
            }
        }

        subtotal = MoneyValidation.Round2(subtotal);
        output[placeholderIndex] = output[placeholderIndex] with { Amount = subtotal };
        return subtotal;
    }

    private static Dictionary<Guid, (decimal Debit, decimal Credit)> ToTotalsDictionary(
        IReadOnlyList<FinancialReportAccountTotalsInput> totals)
    {
        var map = new Dictionary<Guid, (decimal Debit, decimal Credit)>(totals.Count);
        foreach (var item in totals)
        {
            if (map.TryGetValue(item.AccountId, out var existing))
            {
                map[item.AccountId] = (existing.Debit + item.TotalDebit, existing.Credit + item.TotalCredit);
            }
            else
            {
                map[item.AccountId] = (item.TotalDebit, item.TotalCredit);
            }
        }

        return map;
    }

    private static (decimal Debit, decimal Credit) GetTotals(
        Dictionary<Guid, (decimal Debit, decimal Credit)> map,
        Guid accountId) =>
        map.TryGetValue(accountId, out var totals) ? totals : (0m, 0m);
}
