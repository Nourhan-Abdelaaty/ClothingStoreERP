using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class AccountingUseCasesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 22, 14, 30, 0, TimeSpan.Zero);
    private const string AdminUserId = "user-admin-001";

    private static AccountingUseCases CreateUseCases(
        out FakeAccountingStore store,
        out FakePostingEngine postingEngine)
    {
        store = new FakeAccountingStore();
        postingEngine = new FakePostingEngine();
        return new AccountingUseCases(store, postingEngine, new FixedTimeProvider(FixedNow));
    }

    [Fact]
    public async Task CreateAccountNormalizesTextAndPassesSingleAuthoritativeTimestamp()
    {
        var sut = CreateUseCases(out var store, out _);

        var result = await sut.CreateAccountAsync(
            new CreateAccountInput(
                " 5310 ",
                " Office Rent ",
                " إيجار المكتب ",
                AccountType.Expense,
                NormalBalance.Debit,
                IsPostable: true,
                Description: " Monthly rent "),
            AdminUserId);

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastCreateAccount);
        Assert.Equal("5310", store.LastCreateAccount!.Code);
        Assert.Equal("Office Rent", store.LastCreateAccount.NameEn);
        Assert.Equal("إيجار المكتب", store.LastCreateAccount.NameAr);
        Assert.Equal("Monthly rent", store.LastCreateAccount.Description);
        Assert.Equal(FixedNow, store.LastTimestamp);
        Assert.Equal(AdminUserId, store.LastUserId);
    }

    [Fact]
    public async Task CreateAccountRejectsInvalidInputsWithoutCallingStore()
    {
        var sut = CreateUseCases(out var store, out _);

        var result = await sut.CreateAccountAsync(
            new CreateAccountInput(
                "   ",
                "",
                "",
                (AccountType)99,
                (NormalBalance)99,
                IsPostable: true,
                ParentAccountId: Guid.Empty),
            "  ");

        Assert.Equal(AccountingOutcome.ValidationFailed, result.Outcome);
        Assert.Equal(0, store.CallCount);
        Assert.Contains(result.Errors!, e => e.Code == "AccountCodeRequired");
        Assert.Contains(result.Errors!, e => e.Code == "AccountNameEnRequired");
        Assert.Contains(result.Errors!, e => e.Code == "AccountNameArRequired");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidAccountType");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidNormalBalance");
        Assert.Contains(result.Errors!, e => e.Code == "InvalidParentAccountId");
        Assert.Contains(result.Errors!, e => e.Code == "UserIdRequired");
    }

    [Fact]
    public async Task ReclassifyAccountRejectsSelfParentBeforeCallingStore()
    {
        var sut = CreateUseCases(out var store, out _);
        var id = Guid.NewGuid();

        var result = await sut.ReclassifyAccountAsync(
            new ReclassifyAccountInput(id, AccountType.Asset, NormalBalance.Debit, false, id),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, result.Outcome);
        Assert.Contains(result.Errors!, e => e.Code == "AccountCannotBeOwnParent");
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task PeriodValidationEnforcesFiscalYearAndMandatoryReopenReason()
    {
        var sut = CreateUseCases(out var store, out _);

        var badYear = await sut.CreateFiscalYearPeriodsAsync(new CreateFiscalYearPeriodsInput(1999), AdminUserId);
        Assert.Equal(AccountingOutcome.ValidationFailed, badYear.Outcome);
        Assert.Contains(badYear.Errors!, e => e.Code == "InvalidFiscalYear");

        var badReopen = await sut.ReopenPeriodAsync(new ReopenPeriodInput(Guid.NewGuid(), "   "), AdminUserId);
        Assert.Equal(AccountingOutcome.ValidationFailed, badReopen.Outcome);
        Assert.Contains(badReopen.Errors!, e => e.Code == "ReopenReasonRequired");

        Assert.Equal(0, store.CallCount);

        var goodReopen = await sut.ReopenPeriodAsync(new ReopenPeriodInput(Guid.NewGuid(), " Audit fix "), AdminUserId);
        Assert.True(goodReopen.Succeeded);
        Assert.Equal("Audit fix", store.LastReopenReason);
        Assert.Equal(FixedNow, store.LastTimestamp);
    }

    [Fact]
    public async Task CreateManualJournalEntryDraftValidatesLinesScaleAndSingleSide()
    {
        var sut = CreateUseCases(out var store, out _);
        var accId = Guid.NewGuid();

        var bad = await sut.CreateManualJournalEntryDraftAsync(
            new CreateManualJournalEntryInput(
                new DateOnly(2026, 12, 22),
                "Bad draft",
                [
                    new JournalEntryLineInput(accId, 10m, 5m),
                    new JournalEntryLineInput(Guid.Empty, 10.123m, 0m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, bad.Outcome);
        Assert.Contains(bad.Errors!, e => e.Code == "LineMustBeSingleSided");
        Assert.Contains(bad.Errors!, e => e.Code == "AccountIdRequired");
        Assert.Contains(bad.Errors!, e => e.Code == "InvalidDebitAmount");
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task ReverseJournalEntryDelegatesToPostingEngineAndMapsConflictOutcomes()
    {
        var sut = CreateUseCases(out _, out var engine);
        var origId = Guid.NewGuid();

        engine.NextReverseResult = PostingResult.Success(Guid.NewGuid(), "JE-2026-000042");
        var ok = await sut.ReverseJournalEntryAsync(
            new ReverseJournalEntryInput(origId, new DateOnly(2026, 12, 25), " Erroneous entry ", " Note "),
            AdminUserId);

        Assert.True(ok.Succeeded);
        Assert.Equal("JE-2026-000042", ok.Value!.EntryNumber);
        Assert.Equal(origId, engine.LastReverseRequest!.OriginalJournalEntryId);
        Assert.Equal(new DateOnly(2026, 12, 25), engine.LastReverseRequest.ReversalDate);
        Assert.Equal("Erroneous entry", engine.LastReverseRequest.ReversalReason);
        Assert.Equal(FixedNow, engine.LastReverseRequest.PostedAtUtc);
        Assert.False(engine.LastReverseRequest.AllowSystemEntryReversal);

        engine.NextReverseResult = PostingResult.Failure(PostingOutcome.PeriodClosed, "PeriodClosed", "ReversalDate");
        var closed = await sut.ReverseJournalEntryAsync(
            new ReverseJournalEntryInput(origId, new DateOnly(2026, 11, 30), "Late void"),
            AdminUserId);

        Assert.Equal(AccountingOutcome.Conflict, closed.Outcome);
        Assert.Contains(closed.Errors!, e => e.Code == "PeriodClosed");
    }

    [Fact]
    public async Task PostOpeningBalancesRequiresBalancedLinesAndSubledgerReferenceIds()
    {
        var sut = CreateUseCases(out var store, out _);

        var unbalancedAndMissingRef = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Opening balances",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.AccountsReceivable, 500m, 0m, OpeningBalanceSubledgerType.Customer, ReferenceEntityId: null),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 400m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, unbalancedAndMissingRef.Outcome);
        Assert.Contains(unbalancedAndMissingRef.Errors!, e => e.Code == "ReferenceEntityIdRequired");
        Assert.Contains(unbalancedAndMissingRef.Errors!, e => e.Code == "UnbalancedJournalEntry");
        Assert.Equal(0, store.CallCount);

        var valid = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Opening balances",
                [
                    new AccountingOpeningBalanceLineInput(null, " accounts_receivable ", 500m, 0m, OpeningBalanceSubledgerType.Customer, Guid.NewGuid()),
                    new AccountingOpeningBalanceLineInput(null, " opening_balance_equity ", 0m, 500m)
                ]),
            AdminUserId);

        Assert.True(valid.Succeeded);
        Assert.Equal(AccountingMappingKeys.AccountsReceivable, store.LastOpeningBalances!.Lines[0].MappingKey);
        Assert.Equal(FixedNow, store.LastTimestamp);
    }

    [Fact]
    public async Task RemapAccountNormalizesMappingKeyToUpperCase()
    {
        var sut = CreateUseCases(out var store, out _);

        var result = await sut.RemapAccountAsync(
            new RemapAccountInput(" cash_on_hand ", Guid.NewGuid()),
            AdminUserId);

        Assert.True(result.Succeeded);
        Assert.Equal(AccountingMappingKeys.CashOnHand, store.LastRemapKey);
    }

    [Fact]
    public async Task ReportsAndSearchValidateDateRangesAndPagination()
    {
        var sut = CreateUseCases(out var store, out _);

        var badSearch = await sut.SearchJournalEntriesAsync(
            new JournalEntrySearchCriteria(
                FromDate: new DateOnly(2026, 12, 31),
                ToDate: new DateOnly(2026, 12, 1),
                PageNumber: 0,
                PageSize: 500));
        Assert.Equal(AccountingOutcome.ValidationFailed, badSearch.Outcome);
        Assert.Contains(badSearch.Errors!, e => e.Code == "InvalidDateRange");
        Assert.Contains(badSearch.Errors!, e => e.Code == "InvalidPageNumber");
        Assert.Contains(badSearch.Errors!, e => e.Code == "InvalidPageSize");

        var badLedger = await sut.GetAccountLedgerAsync(
            new AccountLedgerCriteria(Guid.Empty, new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1)));
        Assert.Equal(AccountingOutcome.ValidationFailed, badLedger.Outcome);

        var badTrial = await sut.GetTrialBalanceAsync(
            new TrialBalanceCriteria(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1)));
        Assert.Equal(AccountingOutcome.ValidationFailed, badTrial.Outcome);

        var badDiscount = await sut.GetPurchaseDiscountReportAsync(
            new PurchaseDiscountReportCriteria(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1)));
        Assert.Equal(AccountingOutcome.ValidationFailed, badDiscount.Outcome);

        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task OpeningBalanceLinesEnforceAccountOrMappingXor()
    {
        var sut = CreateUseCases(out var store, out _);
        var accountId = Guid.NewGuid();

        var accountOnly = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Account ID only",
                [
                    new AccountingOpeningBalanceLineInput(accountId, null, 100m, 0m),
                    new AccountingOpeningBalanceLineInput(Guid.NewGuid(), null, 0m, 100m)
                ]),
            AdminUserId);
        Assert.True(accountOnly.Succeeded);

        var mappingOnly = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Mapping key only",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 100m, 0m),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);
        Assert.True(mappingOnly.Succeeded);

        var callsBeforeInvalid = store.CallCount;
        var invalidXor = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Neither and both",
                [
                    new AccountingOpeningBalanceLineInput(null, null, 100m, 0m),
                    new AccountingOpeningBalanceLineInput(accountId, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, invalidXor.Outcome);
        Assert.Contains(invalidXor.Errors!, e => e.Code == "AccountOrMappingRequired");
        Assert.Contains(invalidXor.Errors!, e => e.Code == "AccountAndMappingMutuallyExclusive");
        Assert.Equal(callsBeforeInvalid, store.CallCount);
    }

    [Theory]
    [InlineData(OpeningBalanceSubledgerType.Customer)]
    [InlineData(OpeningBalanceSubledgerType.Supplier)]
    [InlineData(OpeningBalanceSubledgerType.Inventory)]
    public async Task OpeningBalanceLinesRejectDuplicateAndMissingSubledgerReferences(OpeningBalanceSubledgerType subledgerType)
    {
        var sut = CreateUseCases(out var store, out _);
        var entityId = Guid.NewGuid();

        var missing = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Missing ref",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 100m, 0m, subledgerType, null),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, missing.Outcome);
        Assert.Contains(missing.Errors!, e => e.Code == "ReferenceEntityIdRequired");

        var duplicate = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Duplicate ref",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 50m, 0m, subledgerType, entityId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 50m, 0m, subledgerType, entityId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, duplicate.Outcome);
        Assert.Contains(duplicate.Errors!, e => e.Code == "DuplicateOpeningBalanceSubledgerReference");
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task OpeningBalanceAllowsSameCustomerOrSupplierForBothReceivablePayableAndCredit()
    {
        var sut = CreateUseCases(out var store, out _);
        var customerId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();

        Assert.Equal(OpeningBalanceSubledgerType.Customer, AccountingUseCases.ResolveOpeningBalanceSubledgerType(AccountingMappingKeys.AccountsReceivable));
        Assert.Equal(OpeningBalanceSubledgerType.CustomerCredit, AccountingUseCases.ResolveOpeningBalanceSubledgerType(AccountingMappingKeys.CustomerCreditLiability));
        Assert.Equal(OpeningBalanceSubledgerType.Supplier, AccountingUseCases.ResolveOpeningBalanceSubledgerType(AccountingMappingKeys.AccountsPayable));
        Assert.Equal(OpeningBalanceSubledgerType.SupplierCredit, AccountingUseCases.ResolveOpeningBalanceSubledgerType(AccountingMappingKeys.SupplierCreditReceivable));

        var result = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Dual party OB",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.AccountsReceivable, 500m, 0m, OpeningBalanceSubledgerType.Customer, customerId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.SupplierCreditReceivable, 200m, 0m, OpeningBalanceSubledgerType.SupplierCredit, supplierId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.AccountsPayable, 0m, 300m, OpeningBalanceSubledgerType.Supplier, supplierId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CustomerCreditLiability, 0m, 100m, OpeningBalanceSubledgerType.CustomerCredit, customerId),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 300m)
                ]),
            AdminUserId);

        Assert.True(result.Succeeded);
        Assert.NotNull(store.LastOpeningBalances);
        Assert.Equal(5, store.LastOpeningBalances!.Lines.Count);
    }

    [Fact]
    public async Task OpeningBalanceGeneralLedgerRejectsNonNullReferenceAndAcceptsNull()
    {
        var sut = CreateUseCases(out var store, out _);

        var withRef = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "GL with ref",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 100m, 0m, OpeningBalanceSubledgerType.GeneralLedger, Guid.NewGuid()),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, withRef.Outcome);
        Assert.Contains(withRef.Errors!, e => e.Code == "GeneralLedgerReferenceNotAllowed");
        Assert.Equal(0, store.CallCount);

        var withoutRef = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "GL without ref",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, 100m, 0m, OpeningBalanceSubledgerType.GeneralLedger, null),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 100m)
                ]),
            AdminUserId);

        Assert.True(withoutRef.Succeeded);
        Assert.Equal(1, store.CallCount);
    }

    [Fact]
    public async Task MoneyValidationRejectsAmountsGreaterThanMaxValue()
    {
        var sut = CreateUseCases(out var store, out _);
        var tooLarge = MoneyValidation.MaxValue + 0.01m;

        var manualResult = await sut.CreateManualJournalEntryDraftAsync(
            new CreateManualJournalEntryInput(
                new DateOnly(2026, 12, 22),
                "Overflow test",
                [
                    new JournalEntryLineInput(Guid.NewGuid(), tooLarge, 0m),
                    new JournalEntryLineInput(Guid.NewGuid(), 0m, tooLarge)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, manualResult.Outcome);
        Assert.Contains(manualResult.Errors!, e => e.Code == "InvalidDebitAmount");
        Assert.Contains(manualResult.Errors!, e => e.Code == "InvalidCreditAmount");

        var openingResult = await sut.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                new DateOnly(2026, 1, 1),
                "Opening overflow",
                [
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.CashOnHand, tooLarge, 0m),
                    new AccountingOpeningBalanceLineInput(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, tooLarge)
                ]),
            AdminUserId);

        Assert.Equal(AccountingOutcome.ValidationFailed, openingResult.Outcome);
        Assert.Contains(openingResult.Errors!, e => e.Code == "InvalidDebitAmount");
        Assert.Contains(openingResult.Errors!, e => e.Code == "InvalidCreditAmount");
        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task FinancialReportQueriesValidateDates()
    {
        var sut = CreateUseCases(out var store, out _);

        var isResult = await sut.GetIncomeStatementAsync(new IncomeStatementCriteria(new(2026, 12, 31), new(2026, 1, 1)));
        Assert.Equal(AccountingOutcome.ValidationFailed, isResult.Outcome);
        Assert.Contains(isResult.Errors!, e => e.Code == "InvalidDateRange");

        var bsResult = await sut.GetBalanceSheetAsync(new BalanceSheetCriteria(default));
        Assert.Equal(AccountingOutcome.ValidationFailed, bsResult.Outcome);
        Assert.Contains(bsResult.Errors!, e => e.Code == "InvalidDate");

        var cfResult = await sut.GetCashFlowStatementAsync(new CashFlowStatementCriteria(new(2026, 6, 2), new(2026, 6, 1)));
        Assert.Equal(AccountingOutcome.ValidationFailed, cfResult.Outcome);
        Assert.Contains(cfResult.Errors!, e => e.Code == "InvalidDateRange");

        Assert.Equal(0, store.CallCount);
    }

    [Fact]
    public async Task CancelledStoreCallPropagatesCancelledOutcome()
    {
        var sut = CreateUseCases(out var store, out _);
        store.ThrowCancelled = true;

        var result = await sut.GetAccountsAsync();
        Assert.Equal(AccountingOutcome.Cancelled, result.Outcome);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakePostingEngine : IAccountingPostingEngine
    {
        public JournalReversalRequest? LastReverseRequest { get; private set; }
        public PostingResult NextReverseResult { get; set; } = PostingResult.Success(Guid.NewGuid(), "JE-2026-000001");

        public Task<PostingResult> PostAsync(JournalPostingRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(PostingResult.Success(Guid.NewGuid(), "JE-2026-000001"));

        public Task<PostingResult> ReverseAsync(JournalReversalRequest request, CancellationToken cancellationToken = default)
        {
            LastReverseRequest = request;
            return Task.FromResult(NextReverseResult);
        }

        public Task<AccountingResult<Guid>> ResolveAccountIdAsync(string mappingKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(AccountingResult<Guid>.Success(Guid.NewGuid()));
    }

    private sealed class FakeAccountingStore : IAccountingStore
    {
        public int CallCount { get; private set; }
        public bool ThrowCancelled { get; set; }
        public DateTimeOffset LastTimestamp { get; private set; }
        public string? LastUserId { get; private set; }
        public CreateAccountInput? LastCreateAccount { get; private set; }
        public string? LastReopenReason { get; private set; }
        public PostOpeningBalancesInput? LastOpeningBalances { get; private set; }
        public string? LastRemapKey { get; private set; }

        private void Track(DateTimeOffset timestampUtc, string userId)
        {
            CallCount++;
            LastTimestamp = timestampUtc;
            LastUserId = userId;
            if (ThrowCancelled) throw new OperationCanceledException();
        }

        public Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(bool includeInactive, CancellationToken cancellationToken)
        {
            CallCount++;
            if (ThrowCancelled) throw new OperationCanceledException();
            return Task.FromResult(AccountingResult<IReadOnlyList<AccountDto>>.Success([]));
        }

        public Task<AccountingResult<AccountDto>> GetAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<AccountDto>.NotFound("AccountNotFound"));

        public Task<AccountingResult<Guid>> CreateAccountAsync(CreateAccountInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            LastCreateAccount = input;
            return Task.FromResult(AccountingResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<AccountingResult> UpdateAccountDetailsAsync(UpdateAccountDetailsInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult> ChangeAccountCodeAsync(ChangeAccountCodeInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult> ReclassifyAccountAsync(ReclassifyAccountInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult> SetAccountActiveAsync(Guid accountId, bool isActive, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(int? fiscalYear, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Success([]));

        public Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(Guid periodId, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Success([]));

        public Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(int fiscalYear, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult<IReadOnlyList<Guid>>.Success([]));
        }

        public Task<AccountingResult> ClosePeriodAsync(ClosePeriodInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult> ReopenPeriodAsync(ReopenPeriodInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            LastReopenReason = input.Reason;
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(JournalEntrySearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<PagedResult<JournalEntrySummaryDto>>.Success(new PagedResult<JournalEntrySummaryDto>([], 1, 25, 0)));

        public Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(Guid journalEntryId, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<JournalEntryDetailsDto>.NotFound("JournalEntryNotFound"));

        public Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(CreateManualJournalEntryInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<AccountingResult> UpdateManualJournalEntryDraftAsync(UpdateManualJournalEntryInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(Guid journalEntryId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult<string>.Success("JE-2026-000001"));
        }

        public Task<AccountingResult> CancelManualJournalEntryDraftAsync(Guid journalEntryId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<AccountingSettingsDto>.Success(new AccountingSettingsDto(null, 1, "EGP", FixedNow, AdminUserId)));

        public Task<AccountingResult> SetCutoverDateAsync(DateOnly cutoverDate, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Success([]));

        public Task<AccountingResult<Guid>> PostOpeningBalancesAsync(PostOpeningBalancesInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            LastOpeningBalances = input;
            return Task.FromResult(AccountingResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<IReadOnlyList<AccountMappingDto>>.Success([]));

        public Task<AccountingResult> RemapAccountAsync(RemapAccountInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            Track(timestampUtc, performedByUserId);
            LastRemapKey = input.MappingKey;
            return Task.FromResult(AccountingResult.Success());
        }

        public Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(AccountLedgerCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<AccountLedgerResult>.NotFound("AccountNotFound"));

        public Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(TrialBalanceCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<TrialBalanceResult>.Success(new TrialBalanceResult(criteria.FromDate, criteria.ToDate, 0m, 0m, 0m, 0m, 0m, 0m, true, [])));

        public Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(PurchaseDiscountReportCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<PurchaseDiscountReportResult>.Success(new PurchaseDiscountReportResult(criteria.FromDate, criteria.ToDate, 0m, 0m, 0m)));

        public Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(IncomeStatementCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<IncomeStatementResult>.Success(new IncomeStatementResult(
                criteria.FromDate, criteria.ToDate, criteria.IncludeZeroBalances,
                [], 0m, 0m, 0m, 0m, 0m, [], 0m, 0m, 0m, 0m, [], 0m, 0m, 0m, 0m, 0m, [], 0m, 0m,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(BalanceSheetCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<BalanceSheetResult>.Success(new BalanceSheetResult(
                criteria.AsOfDate, criteria.AsOfDate, criteria.IncludeZeroBalances,
                [], 0m, [], 0m, 0m, [], 0m, [], 0m, 0m, [], 0m, 0m, false, 0m, 0m, 0m, 0m, 0m, true,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(CashFlowStatementCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<CashFlowStatementResult>.Success(new CashFlowStatementResult(
                criteria.FromDate, criteria.ToDate, 0m, 0m, 0m, [], 0m, [], 0m, [], 0m, [], 0m, false, [], 0m, 0m, 0m, 0m, 0m, true,
                FinancialReportPeriodWarningDto.None)));

        public Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(DateOnly asOfDate, CancellationToken cancellationToken) =>
            Task.FromResult(AccountingResult<SubledgerReconciliationResult>.Success(new SubledgerReconciliationResult(asOfDate, [])));
    }
}
