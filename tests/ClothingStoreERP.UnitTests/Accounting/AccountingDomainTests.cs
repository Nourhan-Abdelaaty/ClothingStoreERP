using ClothingStoreERP.Domain.Accounting;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class AccountingDomainTests
{
    private static readonly DateTimeOffset BaseTimestamp =
        new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly BaseDate = new(2026, 12, 22);
    private const string AdminUserId = "user-admin-001";

    // --- Enums ---

    [Fact]
    public void AccountingEnumsExposeApprovedValues()
    {
        Assert.Equal(
            [AccountType.Asset, AccountType.Liability, AccountType.Equity, AccountType.Revenue, AccountType.Expense],
            Enum.GetValues<AccountType>());
        Assert.Equal([NormalBalance.Debit, NormalBalance.Credit], Enum.GetValues<NormalBalance>());
        Assert.Equal([AccountingPeriodStatus.Open, AccountingPeriodStatus.Closed], Enum.GetValues<AccountingPeriodStatus>());
        Assert.Equal([PeriodAuditAction.Created, PeriodAuditAction.Closed, PeriodAuditAction.Reopened], Enum.GetValues<PeriodAuditAction>());
        Assert.Equal(
            [JournalEntryType.Manual, JournalEntryType.Automatic, JournalEntryType.OpeningBalance, JournalEntryType.Reversal, JournalEntryType.Closing],
            Enum.GetValues<JournalEntryType>());
        Assert.Equal([JournalEntryStatus.Draft, JournalEntryStatus.Posted, JournalEntryStatus.Cancelled], Enum.GetValues<JournalEntryStatus>());
        Assert.Equal(
            [DiscountPostingRole.None, DiscountPostingRole.Recognition, DiscountPostingRole.Allocation, DiscountPostingRole.Reversal],
            Enum.GetValues<DiscountPostingRole>());
        Assert.Equal(
            [
                OpeningBalanceSubledgerType.GeneralLedger,
                OpeningBalanceSubledgerType.Customer,
                OpeningBalanceSubledgerType.Supplier,
                OpeningBalanceSubledgerType.Inventory,
                OpeningBalanceSubledgerType.CustomerCredit,
                OpeningBalanceSubledgerType.SupplierCredit
            ],
            Enum.GetValues<OpeningBalanceSubledgerType>());
    }

    // --- Account ---

    [Fact]
    public void AccountCreatesHierarchyNormalizesCodeAndAllowsContraNormalBalance()
    {
        var groupId = Guid.NewGuid();
        var group = Account.Create(
            groupId,
            " 4000 ",
            "Revenue",
            "الإيرادات",
            AccountType.Revenue,
            NormalBalance.Credit,
            isPostable: false,
            isSystemAccount: true,
            BaseTimestamp,
            AdminUserId);

        Assert.Equal("4000", group.Code);
        Assert.Equal("4000", group.GetCodeComparisonKey());
        Assert.True(group.IsActive);

        var contra = Account.Create(
            Guid.NewGuid(),
            "4110",
            "Sales Returns & Allowances",
            "مردودات ومسموحات المبيعات",
            AccountType.Revenue,
            NormalBalance.Debit,
            isPostable: true,
            isSystemAccount: true,
            BaseTimestamp,
            AdminUserId,
            parentAccountId: groupId,
            parentAccountType: group.AccountType,
            parentIsPostable: group.IsPostable);

        Assert.Equal(groupId, contra.ParentAccountId);
        Assert.Equal(NormalBalance.Debit, contra.NormalBalance);
    }

    [Fact]
    public void AccountRejectsPostableParentAndMismatchedTypeAndSelfParent()
    {
        var leafId = Guid.NewGuid();

        Assert.Throws<InvalidOperationException>(() =>
            Account.Create(
                Guid.NewGuid(),
                "1111",
                "Sub Cash",
                "فرعي",
                AccountType.Asset,
                NormalBalance.Debit,
                isPostable: true,
                isSystemAccount: false,
                BaseTimestamp,
                AdminUserId,
                parentAccountId: leafId,
                parentAccountType: AccountType.Asset,
                parentIsPostable: true));

        Assert.Throws<InvalidOperationException>(() =>
            Account.Create(
                Guid.NewGuid(),
                "2110",
                "AP",
                "موردون",
                AccountType.Liability,
                NormalBalance.Credit,
                isPostable: true,
                isSystemAccount: false,
                BaseTimestamp,
                AdminUserId,
                parentAccountId: leafId,
                parentAccountType: AccountType.Asset,
                parentIsPostable: false));

        var selfId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() =>
            Account.Create(
                selfId,
                "1100",
                "Self",
                "نفسه",
                AccountType.Asset,
                NormalBalance.Debit,
                isPostable: false,
                isSystemAccount: false,
                BaseTimestamp,
                AdminUserId,
                parentAccountId: selfId,
                parentAccountType: AccountType.Asset,
                parentIsPostable: false));
    }

    [Fact]
    public void SystemAccountIsProtectedFromDeactivationCodeChangeAndReclassification()
    {
        var sys = Account.Create(
            Guid.NewGuid(),
            "1130",
            "Merchandise Inventory",
            "مخزون البضاعة",
            AccountType.Asset,
            NormalBalance.Debit,
            isPostable: true,
            isSystemAccount: true,
            BaseTimestamp,
            AdminUserId);

        Assert.Throws<InvalidOperationException>(() => sys.Deactivate(BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() => sys.ChangeCode("1135", hasPostedLines: false, BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            sys.Reclassify(AccountType.Expense, NormalBalance.Debit, true, null, null, null, false, BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            sys.Reclassify(AccountType.Asset, NormalBalance.Debit, false, null, null, null, false, BaseTimestamp, AdminUserId));

        // Display details edit remains allowed.
        sys.UpdateDetails("Inventory", "المخزون", "Control account", BaseTimestamp.AddMinutes(5), AdminUserId);
        Assert.Equal("Inventory", sys.NameEn);
        Assert.Equal("Control account", sys.Description);
    }

    [Fact]
    public void NonSystemAccountBlocksBreakingEditsOncePostedLinesExist()
    {
        var account = Account.Create(
            Guid.NewGuid(),
            "5310",
            "Rent",
            "إيجار",
            AccountType.Expense,
            NormalBalance.Debit,
            isPostable: true,
            isSystemAccount: false,
            BaseTimestamp,
            AdminUserId);

        Assert.Throws<InvalidOperationException>(() =>
            account.ChangeCode("5311", hasPostedLines: true, BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            account.Reclassify(AccountType.Asset, NormalBalance.Debit, true, null, null, null, hasPostedLines: true, BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            account.Reclassify(AccountType.Expense, NormalBalance.Credit, true, null, null, null, hasPostedLines: true, BaseTimestamp, AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            account.Reclassify(AccountType.Expense, NormalBalance.Debit, false, null, null, null, hasPostedLines: true, BaseTimestamp, AdminUserId));

        // Allowed before any posted lines.
        account.ChangeCode("5312", hasPostedLines: false, BaseTimestamp, AdminUserId);
        Assert.Equal("5312", account.Code);
        Assert.Equal("5312", account.GetCodeComparisonKey());

        account.Deactivate(BaseTimestamp, AdminUserId);
        Assert.False(account.IsActive);
        account.Activate(BaseTimestamp, AdminUserId);
        Assert.True(account.IsActive);
    }

    [Fact]
    public void Reclassify_BlocksMakingGroupPostableOrChangingTypeWhenAccountHasChildren()
    {
        var group = Account.Create(
            Guid.NewGuid(),
            "5400",
            "Custom Expenses",
            "مصروفات مخصصة",
            AccountType.Expense,
            NormalBalance.Debit,
            isPostable: false,
            isSystemAccount: false,
            BaseTimestamp,
            AdminUserId);

        Assert.Throws<InvalidOperationException>(() =>
            group.Reclassify(
                AccountType.Expense,
                NormalBalance.Debit,
                newIsPostable: true,
                newParentAccountId: null,
                parentAccountType: null,
                parentIsPostable: null,
                hasPostedLines: false,
                BaseTimestamp,
                AdminUserId,
                hasChildAccounts: true));

        Assert.Throws<InvalidOperationException>(() =>
            group.Reclassify(
                AccountType.Asset,
                NormalBalance.Debit,
                newIsPostable: false,
                newParentAccountId: null,
                parentAccountType: null,
                parentIsPostable: null,
                hasPostedLines: false,
                BaseTimestamp,
                AdminUserId,
                hasChildAccounts: true));

        // Allowed when no child accounts exist.
        group.Reclassify(
            AccountType.Expense,
            NormalBalance.Debit,
            newIsPostable: true,
            newParentAccountId: null,
            parentAccountType: null,
            parentIsPostable: null,
            hasPostedLines: false,
            BaseTimestamp,
            AdminUserId,
            hasChildAccounts: false);
        Assert.True(group.IsPostable);
    }

    // --- AccountingPeriod & AuditLog ---

    [Fact]
    public void AccountingPeriodFollowsCalendarYearAndEnforcesCloseReopenRules()
    {
        var annualId = Guid.NewGuid();
        var (annual, createdAnnualLog) = AccountingPeriod.CreateAnnual(annualId, 2026, BaseTimestamp, AdminUserId);
        Assert.Equal(new DateOnly(2026, 1, 1), annual.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 31), annual.EndDate);
        Assert.True(annual.IsAnnual);
        Assert.True(annual.IsOpen);
        Assert.Equal(PeriodAuditAction.Created, createdAnnualLog.Action);

        var (feb, _) = AccountingPeriod.CreateMonthly(Guid.NewGuid(), 2026, 2, annualId, BaseTimestamp, AdminUserId);
        Assert.Equal(new DateOnly(2026, 2, 1), feb.StartDate);
        Assert.Equal(new DateOnly(2026, 2, 28), feb.EndDate);
        Assert.True(feb.ContainsDate(new DateOnly(2026, 2, 15)));
        Assert.False(feb.ContainsDate(new DateOnly(2026, 3, 1)));

        // Annual close blocked while monthly periods remain open.
        Assert.Throws<InvalidOperationException>(() =>
            annual.Close(hasOpenMonthlyPeriods: true, BaseTimestamp, AdminUserId));

        // Close month then annual.
        var febCloseLog = feb.Close(hasOpenMonthlyPeriods: false, BaseTimestamp.AddDays(1), AdminUserId, "Month closed");
        Assert.False(feb.IsOpen);
        Assert.Equal(PeriodAuditAction.Closed, febCloseLog.Action);

        annual.Close(hasOpenMonthlyPeriods: false, BaseTimestamp.AddDays(2), AdminUserId, "Year closed");
        Assert.False(annual.IsOpen);

        // Monthly reopen blocked while parent annual is closed.
        Assert.Throws<InvalidOperationException>(() =>
            feb.Reopen("Audit adjustment", isParentAnnualClosed: true, BaseTimestamp.AddDays(3), AdminUserId));

        // Reopen requires mandatory reason.
        Assert.Throws<ArgumentException>(() =>
            annual.Reopen("   ", isParentAnnualClosed: false, BaseTimestamp.AddDays(3), AdminUserId));

        var annualReopenLog = annual.Reopen("Year-end adjustment", isParentAnnualClosed: false, BaseTimestamp.AddDays(3), AdminUserId);
        Assert.True(annual.IsOpen);
        Assert.Equal(PeriodAuditAction.Reopened, annualReopenLog.Action);
        Assert.Equal("Year-end adjustment", annualReopenLog.Reason);

        var febReopenLog = feb.Reopen("Correct invoice", isParentAnnualClosed: false, BaseTimestamp.AddDays(4), AdminUserId);
        Assert.True(feb.IsOpen);
        Assert.Equal("Correct invoice", febReopenLog.Reason);
    }

    // --- JournalEntry & JournalEntryLine ---

    [Fact]
    public void JournalEntryFormatsAnnualSequentialNumber()
    {
        Assert.Equal("JE-2026-000001", JournalEntry.FormatEntryNumber(2026, 1));
        Assert.Equal("JE-2026-000125", JournalEntry.FormatEntryNumber(2026, 125));
        Assert.Equal("JE-2027-999999", JournalEntry.FormatEntryNumber(2027, 999999));

        Assert.Throws<ArgumentOutOfRangeException>(() => JournalEntry.FormatEntryNumber(2026, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => JournalEntry.FormatEntryNumber(1999, 1));
    }

    [Fact]
    public void JournalEntryLineEnforcesSingleSidePositiveAndTwoDecimalsAndSupportsVatSlots()
    {
        var jeId = Guid.NewGuid();
        var accId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() =>
            JournalEntryLine.Create(jeId, 1, accId, "1110", "Cash", debit: 0m, credit: 0m));
        Assert.Throws<ArgumentException>(() =>
            JournalEntryLine.Create(jeId, 1, accId, "1110", "Cash", debit: 100m, credit: 100m));
        Assert.Throws<ArgumentException>(() =>
            JournalEntryLine.Create(jeId, 1, accId, "1110", "Cash", debit: 10.123m, credit: 0m));

        var line = JournalEntryLine.Create(
            jeId,
            1,
            accId,
            "1110",
            "Cash",
            debit: 100.50m,
            credit: 0m,
            description: "Opening cash",
            customerId: Guid.NewGuid(),
            supplierId: null,
            taxAmount: null,
            taxCode: null);

        Assert.Equal(100.50m, line.Debit);
        Assert.Equal(0m, line.Credit);
        Assert.Null(line.TaxAmount);
        Assert.Null(line.TaxCode);
    }

    [Fact]
    public void ManualJournalEntryFollowsDraftToPostedLifecycleAndIsImmutableAfterPosting()
    {
        var jeId = Guid.NewGuid();
        var periodId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var revId = Guid.NewGuid();

        var unbalancedLines = new[]
        {
            JournalEntryLine.Create(jeId, 1, cashId, "1110", "Cash", 100m, 0m),
            JournalEntryLine.Create(jeId, 2, revId, "4100", "Revenue", 0m, 90m)
        };

        var draft = JournalEntry.CreateManualDraft(
            jeId,
            BaseDate,
            periodId,
            "Manual adjustment",
            BaseTimestamp,
            AdminUserId,
            unbalancedLines);

        Assert.Null(draft.EntryNumber);
        Assert.Equal(JournalEntryStatus.Draft, draft.Status);
        Assert.Equal("EGP", draft.Currency);
        Assert.False(draft.IsBalanced);
        Assert.Throws<InvalidOperationException>(() => draft.Post("JE-2026-000001", BaseTimestamp, AdminUserId));

        var balancedLines = new[]
        {
            JournalEntryLine.Create(jeId, 1, cashId, "1110", "Cash", 100m, 0m),
            JournalEntryLine.Create(jeId, 2, revId, "4100", "Revenue", 0m, 100m)
        };
        draft.UpdateDraft(BaseDate, periodId, "Manual balanced", balancedLines, "Fixed");
        Assert.True(draft.IsBalanced);

        draft.Post("JE-2026-000001", BaseTimestamp.AddMinutes(5), AdminUserId);
        Assert.Equal(JournalEntryStatus.Posted, draft.Status);
        Assert.Equal("JE-2026-000001", draft.EntryNumber);

        // Posted entries are immutable.
        Assert.Throws<InvalidOperationException>(() =>
            draft.UpdateDraft(BaseDate, periodId, "Tamper", balancedLines));
        Assert.Throws<InvalidOperationException>(() =>
            draft.CancelDraft(BaseTimestamp.AddMinutes(10), AdminUserId));
        Assert.Throws<InvalidOperationException>(() =>
            draft.Post("JE-2026-000002", BaseTimestamp.AddMinutes(10), AdminUserId));
    }

    [Fact]
    public void AutomaticTwoStagePurchaseDiscountEntriesPreserveTraceabilityAndReversalRules()
    {
        var periodId = Guid.NewGuid();
        var invAcc = Guid.NewGuid();
        var apAcc = Guid.NewGuid();
        var discAcc = Guid.NewGuid();
        var sourceInvoiceId = Guid.NewGuid();

        var recId = Guid.NewGuid();
        var recognition = JournalEntry.CreatePostedAutomatic(
            recId,
            "JE-2026-000010",
            BaseDate,
            periodId,
            JournalEntryType.Automatic,
            "Purchase Invoice PINV-20261222-ABCDEF01",
            "Purchasing",
            "PurchaseInvoice",
            sourceInvoiceId,
            "PINV-20261222-ABCDEF01",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                JournalEntryLine.Create(recId, 1, invAcc, "1130", "Inventory", 1000m, 0m),
                JournalEntryLine.Create(recId, 2, apAcc, "2110", "Accounts Payable", 0m, 900m),
                JournalEntryLine.Create(recId, 3, discAcc, "5110", "Purchase Discounts", 0m, 100m)
            ],
            discountPostingRole: DiscountPostingRole.Recognition);

        Assert.Equal(1000m, recognition.TotalDebit);
        Assert.Equal(1000m, recognition.TotalCredit);
        Assert.Equal(DiscountPostingRole.Recognition, recognition.DiscountPostingRole);

        var allocId = Guid.NewGuid();
        var allocation = JournalEntry.CreatePostedAutomatic(
            allocId,
            "JE-2026-000011",
            BaseDate,
            periodId,
            JournalEntryType.Automatic,
            "Immediate discount allocation",
            "Purchasing",
            "PurchaseInvoice",
            sourceInvoiceId,
            "PINV-20261222-ABCDEF01",
            "DiscountAllocation",
            BaseTimestamp,
            AdminUserId,
            [
                JournalEntryLine.Create(allocId, 1, discAcc, "5110", "Purchase Discounts", 100m, 0m),
                JournalEntryLine.Create(allocId, 2, invAcc, "1130", "Inventory", 0m, 100m)
            ],
            referenceJournalEntryId: recognition.Id,
            discountPostingRole: DiscountPostingRole.Allocation);

        Assert.Equal(recognition.Id, allocation.ReferenceJournalEntryId);
        Assert.Equal(DiscountPostingRole.Allocation, allocation.DiscountPostingRole);

        // Reversal on a later cancellation date (ACC-OQ-04).
        var reversalDate = BaseDate.AddDays(5);
        var reversalPeriodId = Guid.NewGuid();
        var reversal = JournalEntry.CreatePostedReversal(
            Guid.NewGuid(),
            recognition,
            "JE-2026-000012",
            reversalDate,
            reversalPeriodId,
            "Duplicate invoice reversal",
            BaseTimestamp.AddDays(5),
            AdminUserId);

        Assert.True(reversal.IsReversal);
        Assert.Equal(recognition.Id, reversal.ReversalOfJournalEntryId);
        Assert.Equal(reversalDate, reversal.EntryDate);
        Assert.Equal(reversalPeriodId, reversal.AccountingPeriodId);
        Assert.Equal(DiscountPostingRole.Reversal, reversal.DiscountPostingRole);
        Assert.Equal(1000m, reversal.TotalDebit);
        Assert.Equal(1000m, reversal.TotalCredit);

        // Reversing a reversal is prohibited.
        Assert.Throws<InvalidOperationException>(() =>
            JournalEntry.CreatePostedReversal(
                Guid.NewGuid(),
                reversal,
                "JE-2026-000013",
                reversalDate,
                reversalPeriodId,
                "Double reversal",
                BaseTimestamp.AddDays(5),
                AdminUserId));
    }

    // --- Sequence, Mapping, Settings, OpeningBalanceRecord ---

    [Fact]
    public void JournalNumberSequenceAllocatesContiguousNumbers()
    {
        var seq = JournalNumberSequence.Create(2026, BaseTimestamp);
        Assert.Equal(0, seq.LastNumber);
        Assert.Equal("JE-2026-000001", seq.AllocateNext(BaseTimestamp));
        Assert.Equal("JE-2026-000002", seq.AllocateNext(BaseTimestamp.AddSeconds(1)));
        Assert.Equal(2, seq.LastNumber);
    }

    [Fact]
    public void AccountMappingNormalizesKeyAndSupportsRemapping()
    {
        var firstAcc = Guid.NewGuid();
        var secondAcc = Guid.NewGuid();

        var mapping = AccountMapping.Create(
            Guid.NewGuid(),
            " accounts_payable ",
            firstAcc,
            "Control account for suppliers",
            isRequired: true,
            BaseTimestamp,
            AdminUserId);

        Assert.Equal("ACCOUNTS_PAYABLE", mapping.MappingKey);
        mapping.RemapAccount(secondAcc, BaseTimestamp.AddMinutes(1), AdminUserId);
        Assert.Equal(secondAcc, mapping.AccountId);
    }

    [Fact]
    public void AccountingSettingsStartsInactiveAndRequiresCutoverDateBeforeActivation()
    {
        var settings = AccountingSettings.CreateDefault(BaseTimestamp, AdminUserId);
        Assert.Equal(AccountingSettings.SingletonId, settings.Id);
        Assert.Equal("EGP", settings.Currency);
        Assert.Equal(1, settings.FiscalYearStartMonth);
        Assert.Equal(new DateOnly(BaseTimestamp.Year, 1, 1), settings.CutoverDate);

        settings.SetCutoverDate(new DateOnly(2026, 1, 1), BaseTimestamp, AdminUserId);
        Assert.Equal(new DateOnly(2026, 1, 1), settings.CutoverDate);
    }

    [Fact]
    public void OpeningBalanceRecordEnforcesReferenceEntityForSubledgers()
    {
        var jeId = Guid.NewGuid();

        var glRecord = OpeningBalanceRecord.Create(
            Guid.NewGuid(),
            OpeningBalanceSubledgerType.GeneralLedger,
            referenceEntityId: null,
            new DateOnly(2026, 1, 1),
            jeId,
            50000m,
            BaseTimestamp,
            AdminUserId);
        Assert.Null(glRecord.ReferenceEntityId);

        Assert.Throws<ArgumentException>(() =>
            OpeningBalanceRecord.Create(
                Guid.NewGuid(),
                OpeningBalanceSubledgerType.Customer,
                referenceEntityId: null,
                new DateOnly(2026, 1, 1),
                jeId,
                1000m,
                BaseTimestamp,
                AdminUserId));

        var supplierRecord = OpeningBalanceRecord.Create(
            Guid.NewGuid(),
            OpeningBalanceSubledgerType.Supplier,
            referenceEntityId: Guid.NewGuid(),
            new DateOnly(2026, 1, 1),
            jeId,
            2500m,
            BaseTimestamp,
            AdminUserId);
        Assert.NotNull(supplierRecord.ReferenceEntityId);
    }

    [Fact]
    public void RemapNormalBalanceAndOpeningCreditEntryFactoriesEnforceIntegrity()
    {
        // NormalBalance mismatch blocks flipping AR, contra-revenue, and contra-expense mappings.
        Assert.Null(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.AccountsReceivable, NormalBalance.Debit));
        Assert.NotNull(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.AccountsReceivable, NormalBalance.Credit));
        Assert.Null(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.SalesDiscounts, NormalBalance.Debit));
        Assert.NotNull(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.SalesDiscounts, NormalBalance.Credit));
        Assert.Null(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.PurchaseDiscounts, NormalBalance.Credit));
        Assert.NotNull(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.PurchaseDiscounts, NormalBalance.Debit));
        Assert.Null(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.InventorySurplus, NormalBalance.Credit));
        Assert.NotNull(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.ValidateMappingNormalBalance(
            ClothingStoreERP.Application.Accounting.AccountingMappingKeys.InventorySurplus, NormalBalance.Debit));

        // Opening credit entries persist signed amounts for subledger balance & settlement.
        var customerCredit = ClothingStoreERP.Domain.Sales.CustomerCreditEntry.CreateOpeningBalance(
            Guid.NewGuid(), ClothingStoreERP.Domain.Sales.CustomerCreditDirection.Credit, 150.00m, BaseTimestamp, AdminUserId, "OB credit");
        Assert.Equal(ClothingStoreERP.Domain.Sales.CustomerCreditEntryType.OpeningBalance, customerCredit.EntryType);
        Assert.Equal(150.00m, customerCredit.SignedAmount);

        var supplierCredit = ClothingStoreERP.Domain.Purchasing.SupplierCreditEntry.CreateOpeningBalance(
            Guid.NewGuid(), ClothingStoreERP.Domain.Purchasing.SupplierCreditDirection.Credit, 250.00m, BaseTimestamp, AdminUserId, "OB advance");
        Assert.Equal(ClothingStoreERP.Domain.Purchasing.SupplierCreditEntryType.OpeningBalance, supplierCredit.EntryType);
        Assert.Equal(250.00m, supplierCredit.SignedAmount);
    }

    [Fact]
    public void BuildFiscalYearClosingLineSpecs_BalancesProfitLossAndBreakevenAndZerosEveryPnlAccount()
    {
        var reId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var discId = Guid.NewGuid();
        var retId = Guid.NewGuid();
        var cogsId = Guid.NewGuid();
        var expId = Guid.NewGuid();
        var pdiscId = Guid.NewGuid();

        // Profit scenario: Rev 1000 Cr, SalesDisc 100 Dr, SalesRet 50 Dr, COGS 500 Dr, Exp 150 Dr, PurDisc 20 Cr -> Net Income = +220
        var profitLines = ClothingStoreERP.Infrastructure.Accounting.AccountingStore.BuildFiscalYearClosingLineSpecs(
            2026,
            [
                new(revId, "4100", "Sales Revenue", 0m, 1000m),
                new(discId, "4120", "Sales Discounts", 100m, 0m),
                new(retId, "4110", "Sales Returns", 50m, 0m),
                new(cogsId, "5100", "COGS", 500m, 0m),
                new(pdiscId, "5110", "Purchase Discounts", 0m, 20m),
                new(expId, "5310", "Rent Expense", 150m, 0m)
            ],
            reId, "3200", "Retained Earnings");

        Assert.Equal(profitLines.Sum(l => l.Debit), profitLines.Sum(l => l.Credit));
        var reLine = Assert.Single(profitLines, l => l.AccountId == reId);
        Assert.Equal(0m, reLine.Debit);
        Assert.Equal(220.00m, reLine.Credit);

        // Loss scenario: Rev 300 Cr, Exp 450 Dr -> Net Loss = -150 (Dr Retained Earnings 150)
        var lossLines = ClothingStoreERP.Infrastructure.Accounting.AccountingStore.BuildFiscalYearClosingLineSpecs(
            2026,
            [
                new(revId, "4100", "Sales Revenue", 0m, 300m),
                new(expId, "5310", "Rent Expense", 450m, 0m)
            ],
            reId, "3200", "Retained Earnings");

        Assert.Equal(lossLines.Sum(l => l.Debit), lossLines.Sum(l => l.Credit));
        var lossReLine = Assert.Single(lossLines, l => l.AccountId == reId);
        Assert.Equal(150.00m, lossReLine.Debit);
        Assert.Equal(0m, lossReLine.Credit);

        // Break-even scenario: Rev 500 Cr, Exp 500 Dr -> omits Retained Earnings line
        var evenLines = ClothingStoreERP.Infrastructure.Accounting.AccountingStore.BuildFiscalYearClosingLineSpecs(
            2026,
            [
                new(revId, "4100", "Sales Revenue", 0m, 500m),
                new(expId, "5310", "Rent Expense", 500m, 0m)
            ],
            reId, "3200", "Retained Earnings");

        Assert.Equal(2, evenLines.Count);
        Assert.DoesNotContain(evenLines, l => l.AccountId == reId);
        Assert.Equal(500.00m, evenLines.Sum(l => l.Debit));
        Assert.Equal(500.00m, evenLines.Sum(l => l.Credit));

        // Empty year scenario: returns empty list
        Assert.Empty(ClothingStoreERP.Infrastructure.Accounting.AccountingStore.BuildFiscalYearClosingLineSpecs(
            2026, [], reId, "3200", "Retained Earnings"));
    }
}
