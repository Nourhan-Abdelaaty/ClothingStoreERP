using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;

namespace ClothingStoreERP.Application.Accounting;

public static class AccountingDefaults
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const string CurrencyCode = JournalEntry.DefaultCurrency;
}

public enum AccountingOutcome
{
    Succeeded,
    ValidationFailed,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public sealed record AccountingError(
    string Code,
    string? Field = null,
    string? Message = null);

public sealed record AccountingResult(
    AccountingOutcome Outcome,
    IReadOnlyList<AccountingError>? Errors = null)
{
    public bool Succeeded => Outcome == AccountingOutcome.Succeeded;

    public static AccountingResult Success() => new(AccountingOutcome.Succeeded);

    public static AccountingResult Validation(params AccountingError[] errors) =>
        new(AccountingOutcome.ValidationFailed, errors);

    public static AccountingResult Conflict(string code, string? field = null, string? message = null) =>
        new(AccountingOutcome.Conflict, [new AccountingError(code, field, message)]);

    public static AccountingResult NotFound(string code, string? field = null, string? message = null) =>
        new(AccountingOutcome.NotFound, [new AccountingError(code, field, message)]);

    public static AccountingResult Failure(string code, string? message = null) =>
        new(AccountingOutcome.Failure, [new AccountingError(code, null, message)]);

    public static AccountingResult Cancelled() => new(AccountingOutcome.Cancelled);
}

public sealed record AccountingResult<T>(
    AccountingOutcome Outcome,
    T? Value = default,
    IReadOnlyList<AccountingError>? Errors = null)
{
    public bool Succeeded => Outcome == AccountingOutcome.Succeeded;

    public static AccountingResult<T> Success(T value) => new(AccountingOutcome.Succeeded, value);

    public static AccountingResult<T> Validation(params AccountingError[] errors) =>
        new(AccountingOutcome.ValidationFailed, default, errors);

    public static AccountingResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(AccountingOutcome.Conflict, default, [new AccountingError(code, field, message)]);

    public static AccountingResult<T> NotFound(string code, string? field = null, string? message = null) =>
        new(AccountingOutcome.NotFound, default, [new AccountingError(code, field, message)]);

    public static AccountingResult<T> Failure(string code, string? message = null) =>
        new(AccountingOutcome.Failure, default, [new AccountingError(code, null, message)]);

    public static AccountingResult<T> Cancelled() => new(AccountingOutcome.Cancelled);
}

// --- Chart of Accounts ---

public sealed record AccountDto(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    Guid? ParentAccountId,
    AccountType AccountType,
    NormalBalance NormalBalance,
    bool IsPostable,
    bool IsSystemAccount,
    bool IsActive,
    string? Description,
    bool HasPostedLines,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? UpdatedAtUtc,
    string? UpdatedByUserId);

public sealed record CreateAccountInput(
    string Code,
    string NameEn,
    string NameAr,
    AccountType AccountType,
    NormalBalance NormalBalance,
    bool IsPostable,
    Guid? ParentAccountId = null,
    string? Description = null);

public sealed record UpdateAccountDetailsInput(
    Guid AccountId,
    string NameEn,
    string NameAr,
    string? Description = null);

public sealed record ChangeAccountCodeInput(
    Guid AccountId,
    string NewCode);

public sealed record ReclassifyAccountInput(
    Guid AccountId,
    AccountType NewAccountType,
    NormalBalance NewNormalBalance,
    bool NewIsPostable,
    Guid? NewParentAccountId = null);

// --- Accounting Periods ---

public sealed record AccountingPeriodDto(
    Guid Id,
    int FiscalYear,
    int? Month,
    Guid? ParentAnnualPeriodId,
    DateOnly StartDate,
    DateOnly EndDate,
    AccountingPeriodStatus Status,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedByUserId,
    DateTimeOffset? ReopenedAtUtc,
    string? ReopenedByUserId,
    string? LastReopenReason);

public sealed record AccountingPeriodAuditLogDto(
    Guid Id,
    Guid AccountingPeriodId,
    PeriodAuditAction Action,
    string? Reason,
    DateTimeOffset PerformedAtUtc,
    string PerformedByUserId);

public sealed record CreateFiscalYearPeriodsInput(int FiscalYear);

public sealed record ClosePeriodInput(Guid PeriodId, string? Notes = null);

public sealed record ReopenPeriodInput(Guid PeriodId, string Reason);

// --- Journal Entries ---

public sealed record JournalEntrySearchCriteria(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    JournalEntryStatus? Status = null,
    JournalEntryType? EntryType = null,
    string? SourceModule = null,
    string? EntryNumber = null,
    string? SourceDocumentNumber = null,
    int PageNumber = 1,
    int PageSize = AccountingDefaults.DefaultPageSize);

public sealed record JournalEntrySummaryDto(
    Guid Id,
    string? EntryNumber,
    DateOnly EntryDate,
    int FiscalYear,
    JournalEntryType EntryType,
    JournalEntryStatus Status,
    string Description,
    decimal TotalDebit,
    decimal TotalCredit,
    string Currency,
    string? SourceModule,
    string? SourceDocumentType,
    Guid? SourceDocumentId,
    string? SourceDocumentNumber,
    bool IsReversal,
    Guid? ReversalOfJournalEntryId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PostedAtUtc);

public sealed record JournalEntryLineInput(
    Guid AccountId,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    Guid? CustomerId = null,
    Guid? SupplierId = null,
    decimal? TaxAmount = null,
    string? TaxCode = null);

public sealed record JournalEntryLineDto(
    Guid Id,
    int LineNumber,
    Guid AccountId,
    string AccountCodeSnapshot,
    string AccountNameSnapshot,
    decimal Debit,
    decimal Credit,
    string? Description,
    Guid? CustomerId,
    Guid? SupplierId,
    decimal? TaxAmount,
    string? TaxCode);

public sealed record JournalEntryDetailsDto(
    Guid Id,
    string? EntryNumber,
    DateOnly EntryDate,
    int FiscalYear,
    Guid AccountingPeriodId,
    string Currency,
    JournalEntryType EntryType,
    JournalEntryStatus Status,
    string Description,
    string? Notes,
    decimal TotalDebit,
    decimal TotalCredit,
    string? SourceModule,
    string? SourceDocumentType,
    Guid? SourceDocumentId,
    string? SourceDocumentNumber,
    string? PostingKey,
    Guid? ReferenceJournalEntryId,
    DiscountPostingRole DiscountPostingRole,
    bool IsReversal,
    Guid? ReversalOfJournalEntryId,
    Guid? ReversedByJournalEntryId,
    string? ReversalReason,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId,
    DateTimeOffset? PostedAtUtc,
    string? PostedByUserId,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledByUserId,
    IReadOnlyList<JournalEntryLineDto> Lines);

public sealed record CreateManualJournalEntryInput(
    DateOnly EntryDate,
    string Description,
    IReadOnlyList<JournalEntryLineInput> Lines,
    string? Notes = null);

public sealed record UpdateManualJournalEntryInput(
    Guid JournalEntryId,
    DateOnly EntryDate,
    string Description,
    IReadOnlyList<JournalEntryLineInput> Lines,
    string? Notes = null);

public sealed record ReverseJournalEntryInput(
    Guid OriginalJournalEntryId,
    DateOnly ReversalDate,
    string ReversalReason,
    string? Notes = null);

// --- Settings & Opening Balances ---

public sealed record AccountingSettingsDto(
    DateOnly? CutoverDate,
    int FiscalYearStartMonth,
    string Currency,
    bool IsPurchasingIntegrationActive,
    bool IsSalesIntegrationActive,
    bool IsInventoryIntegrationActive,
    DateTimeOffset UpdatedAtUtc,
    string UpdatedByUserId);

public sealed record SetCutoverDateInput(DateOnly CutoverDate);

public sealed record OpeningBalanceRecordDto(
    Guid Id,
    OpeningBalanceSubledgerType SubledgerType,
    Guid? ReferenceEntityId,
    DateOnly CutoverDate,
    Guid JournalEntryId,
    string? JournalEntryNumber,
    decimal Amount,
    DateTimeOffset CreatedAtUtc,
    string CreatedByUserId);

public sealed record AccountingOpeningBalanceLineInput(
    Guid? AccountId,
    string? MappingKey,
    decimal Debit,
    decimal Credit,
    OpeningBalanceSubledgerType SubledgerType = OpeningBalanceSubledgerType.GeneralLedger,
    Guid? ReferenceEntityId = null,
    string? Description = null);

public sealed record PostOpeningBalancesInput(
    DateOnly CutoverDate,
    string Description,
    IReadOnlyList<AccountingOpeningBalanceLineInput> Lines,
    string? Notes = null);

// --- Account Mappings ---

public sealed record AccountMappingDto(
    Guid Id,
    string MappingKey,
    Guid AccountId,
    string AccountCode,
    string AccountNameEn,
    string AccountNameAr,
    string Description,
    bool IsRequired,
    DateTimeOffset UpdatedAtUtc,
    string UpdatedByUserId);

public sealed record RemapAccountInput(string MappingKey, Guid AccountId);

// --- Account Ledger, Trial Balance & Reports (GL-Only Financial Sources) ---

public sealed record AccountLedgerCriteria(
    Guid AccountId,
    DateOnly FromDate,
    DateOnly ToDate,
    Guid? CustomerId = null,
    Guid? SupplierId = null,
    int PageNumber = 1,
    int PageSize = AccountingDefaults.DefaultPageSize);

public sealed record AccountLedgerLineDto(
    Guid JournalEntryId,
    string EntryNumber,
    DateOnly EntryDate,
    string Description,
    string? LineDescription,
    string? SourceModule,
    string? SourceDocumentType,
    Guid? SourceDocumentId,
    string? SourceDocumentNumber,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance);

public sealed record AccountLedgerResult(
    AccountDto Account,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningBalance,
    decimal ClosingBalance,
    decimal PeriodDebitTotal,
    decimal PeriodCreditTotal,
    PagedResult<AccountLedgerLineDto> Lines);

public sealed record TrialBalanceCriteria(
    DateOnly FromDate,
    DateOnly ToDate,
    bool IncludeZeroBalances = false);

public sealed record TrialBalanceLineDto(
    Guid AccountId,
    string Code,
    string NameEn,
    string NameAr,
    AccountType AccountType,
    NormalBalance NormalBalance,
    decimal OpeningDebit,
    decimal OpeningCredit,
    decimal PeriodDebit,
    decimal PeriodCredit,
    decimal ClosingDebit,
    decimal ClosingCredit);

public sealed record TrialBalanceResult(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalOpeningDebit,
    decimal TotalOpeningCredit,
    decimal TotalPeriodDebit,
    decimal TotalPeriodCredit,
    decimal TotalClosingDebit,
    decimal TotalClosingCredit,
    bool IsBalanced,
    IReadOnlyList<TrialBalanceLineDto> Lines,
    FinancialReportPeriodWarningDto? PeriodWarning = null);

public sealed record PurchaseDiscountReportCriteria(
    DateOnly FromDate,
    DateOnly ToDate);

/// <summary>
/// GL-only purchase discount report calculated strictly from posted Recognition minus Reversal lines.
/// Never reads account 5110's clearing balance or double-counts Allocation entries.
/// </summary>
public sealed record PurchaseDiscountReportResult(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal GrossDiscountsRecognized,
    decimal DiscountsReversedOnReturns,
    decimal NetDiscountsRecognized);

// --- Phase 10: Financial Reports (GL-Only, Read-Only) ---

public sealed record FinancialReportPeriodWarningDto(
    bool HasOpenPeriods,
    bool HasReopenedPeriods,
    IReadOnlyList<string> AffectedPeriodLabels)
{
    public bool HasAnyWarning => HasOpenPeriods || HasReopenedPeriods;

    public static FinancialReportPeriodWarningDto None { get; } =
        new(false, false, []);
}

public sealed record FinancialStatementNodeDto(
    Guid? AccountId,
    string Code,
    string NameEn,
    string NameAr,
    Guid? ParentAccountId,
    int Depth,
    bool IsGroup,
    bool IsPostable,
    decimal Amount,
    bool DrillDownUrlEligible);

public sealed record FinancialReportAccountInput(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    AccountType AccountType,
    NormalBalance NormalBalance,
    bool IsPostable,
    bool IsActive,
    Guid? ParentAccountId);

public sealed record FinancialReportAccountTotalsInput(
    Guid AccountId,
    decimal TotalDebit,
    decimal TotalCredit);

public sealed record FinancialReportJournalLineInput(
    Guid JournalEntryId,
    string EntryNumber,
    DateOnly EntryDate,
    JournalEntryType EntryType,
    string EntryDescription,
    Guid AccountId,
    decimal Debit,
    decimal Credit);

/// <summary>
/// Resolved logical account IDs from AccountMappings so report calculations
/// never hardcode GL account codes.
/// </summary>
public sealed record FinancialReportRoleMap(
    Guid? CashOnHandAccountId,
    Guid? BankTransferAccountId,
    Guid? VodafoneCashAccountId,
    Guid? AccountsReceivableAccountId,
    Guid? InventoryAccountId,
    Guid? SupplierCreditReceivableAccountId,
    Guid? AccountsPayableAccountId,
    Guid? CustomerCreditLiabilityAccountId,
    Guid? OwnersCapitalAccountId,
    Guid? RetainedEarningsAccountId,
    Guid? OpeningBalanceEquityAccountId,
    Guid? SalesRevenueAccountId,
    Guid? SalesReturnsAccountId,
    Guid? SalesDiscountsAccountId,
    Guid? CogsAccountId,
    Guid? PurchaseDiscountsAccountId,
    Guid? InventoryAdjustmentAccountId,
    Guid? InventoryShortageAccountId,
    Guid? InventorySurplusAccountId,
    Guid? CurrentAssetsGroupAccountId,
    Guid? CurrentLiabilitiesGroupAccountId);

public sealed record IncomeStatementCriteria(
    DateOnly FromDate,
    DateOnly ToDate,
    bool IncludeZeroBalances = false);

public sealed record IncomeStatementResult(
    DateOnly FromDate,
    DateOnly ToDate,
    bool IncludeZeroBalances,
    IReadOnlyList<FinancialStatementNodeDto> RevenueLines,
    decimal GrossSales,
    decimal SalesReturns,
    decimal SalesDiscounts,
    decimal OtherRevenue,
    decimal NetSales,
    IReadOnlyList<FinancialStatementNodeDto> CogsLines,
    decimal Cogs,
    decimal PurchaseDiscountsClearing,
    decimal TotalCogs,
    decimal GrossProfit,
    IReadOnlyList<FinancialStatementNodeDto> InventoryAdjustmentLines,
    decimal InventoryWriteOffs,
    decimal InventoryShortage,
    decimal InventorySurplusGain,
    decimal NetInventoryAdjustments,
    decimal AdjustedGrossProfit,
    IReadOnlyList<FinancialStatementNodeDto> OperatingExpenseNodes,
    decimal TotalOperatingExpenses,
    decimal NetIncome,
    FinancialReportPeriodWarningDto PeriodWarning);

public sealed record BalanceSheetCriteria(
    DateOnly AsOfDate,
    bool IncludeZeroBalances = false);

public sealed record BalanceSheetResult(
    DateOnly AsOfDate,
    DateOnly DrillDownFromDate,
    bool IncludeZeroBalances,
    IReadOnlyList<FinancialStatementNodeDto> CurrentAssetNodes,
    decimal CurrentAssetsTotal,
    IReadOnlyList<FinancialStatementNodeDto> OtherAssetNodes,
    decimal OtherAssetsTotal,
    decimal TotalAssets,
    IReadOnlyList<FinancialStatementNodeDto> CurrentLiabilityNodes,
    decimal CurrentLiabilitiesTotal,
    IReadOnlyList<FinancialStatementNodeDto> OtherLiabilityNodes,
    decimal OtherLiabilitiesTotal,
    decimal TotalLiabilities,
    IReadOnlyList<FinancialStatementNodeDto> EquityNodes,
    decimal PostedEquityAccountsTotal,
    decimal OpeningBalanceEquityAmount,
    bool HasNonZeroOpeningBalanceEquity,
    decimal PriorYearsUnclosedEarnings,
    decimal CurrentYearEarnings,
    decimal TotalEquity,
    decimal TotalLiabilitiesAndEquity,
    decimal BalanceDifference,
    bool IsBalanced,
    FinancialReportPeriodWarningDto PeriodWarning);

public sealed record CashFlowStatementCriteria(
    DateOnly FromDate,
    DateOnly ToDate);

public sealed record CashFlowLineItemDto(
    string LineKey,
    string? LabelEn,
    string? LabelAr,
    Guid? AccountId,
    string? AccountCode,
    Guid? JournalEntryId,
    string? EntryNumber,
    DateOnly? EntryDate,
    decimal Amount);

public sealed record CashFlowNonCashDisclosureDto(
    Guid JournalEntryId,
    string EntryNumber,
    DateOnly EntryDate,
    string Description,
    decimal TotalDebit);

public sealed record CashFlowStatementResult(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningCash,
    decimal OpeningCashEstablished,
    decimal NetIncome,
    IReadOnlyList<CashFlowLineItemDto> OperatingActivities,
    decimal OperatingCashFlow,
    IReadOnlyList<CashFlowLineItemDto> InvestingActivities,
    decimal InvestingCashFlow,
    IReadOnlyList<CashFlowLineItemDto> FinancingActivities,
    decimal FinancingCashFlow,
    IReadOnlyList<CashFlowLineItemDto> UnclassifiedItems,
    decimal UnclassifiedCashFlow,
    bool HasUnclassifiedItems,
    IReadOnlyList<CashFlowNonCashDisclosureDto> NonCashDisclosures,
    decimal InternalCashTransferGrossTotal,
    decimal ClosingCash,
    decimal ActualNetCashChange,
    decimal ReconciledNetCashChange,
    decimal ReconciliationVariance,
    bool IsReconciled,
    FinancialReportPeriodWarningDto PeriodWarning);

public sealed record SubledgerReconciliationItemDto(
    string MappingKey,
    string AccountCode,
    string AccountNameEn,
    string AccountNameAr,
    decimal GlBalance,
    decimal SubledgerBalance,
    decimal Variance,
    bool IsReconciled,
    bool SubledgerAvailable,
    string? Note = null);

public sealed record SubledgerReconciliationResult(
    DateOnly AsOfDate,
    IReadOnlyList<SubledgerReconciliationItemDto> Items);

// --- Persistence Port (Implemented in Phase 3 Infrastructure) ---

public interface IAccountingStore
{
    Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(
        bool includeInactive,
        CancellationToken cancellationToken);

    Task<AccountingResult<AccountDto>> GetAccountAsync(
        Guid accountId,
        CancellationToken cancellationToken);

    Task<AccountingResult<Guid>> CreateAccountAsync(
        CreateAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> UpdateAccountDetailsAsync(
        UpdateAccountDetailsInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> ChangeAccountCodeAsync(
        ChangeAccountCodeInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> ReclassifyAccountAsync(
        ReclassifyAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> SetAccountActiveAsync(
        Guid accountId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(
        int? fiscalYear,
        CancellationToken cancellationToken);

    Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(
        Guid periodId,
        CancellationToken cancellationToken);

    Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(
        int fiscalYear,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> ClosePeriodAsync(
        ClosePeriodInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> ReopenPeriodAsync(
        ReopenPeriodInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(
        JournalEntrySearchCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(
        Guid journalEntryId,
        CancellationToken cancellationToken);

    Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(
        CreateManualJournalEntryInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> UpdateManualJournalEntryDraftAsync(
        UpdateManualJournalEntryInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(
        Guid journalEntryId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult> CancelManualJournalEntryDraftAsync(
        Guid journalEntryId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(
        CancellationToken cancellationToken);

    Task<AccountingResult> SetCutoverDateAsync(
        DateOnly cutoverDate,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(
        CancellationToken cancellationToken);

    Task<AccountingResult<Guid>> PostOpeningBalancesAsync(
        PostOpeningBalancesInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(
        CancellationToken cancellationToken);

    Task<AccountingResult> RemapAccountAsync(
        RemapAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken);

    Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(
        AccountLedgerCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(
        TrialBalanceCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(
        PurchaseDiscountReportCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(
        IncomeStatementCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(
        BalanceSheetCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(
        CashFlowStatementCriteria criteria,
        CancellationToken cancellationToken);

    Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken);
}

// --- Application Use-Case Port ---

public interface IAccountingUseCases
{
    Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<AccountDto>> GetAccountAsync(
        Guid accountId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<Guid>> CreateAccountAsync(
        CreateAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> UpdateAccountDetailsAsync(
        UpdateAccountDetailsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> ChangeAccountCodeAsync(
        ChangeAccountCodeInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> ReclassifyAccountAsync(
        ReclassifyAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> DeactivateAccountAsync(
        Guid accountId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> ActivateAccountAsync(
        Guid accountId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(
        int? fiscalYear = null,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(
        Guid periodId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(
        CreateFiscalYearPeriodsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> ClosePeriodAsync(
        ClosePeriodInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> ReopenPeriodAsync(
        ReopenPeriodInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(
        JournalEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(
        Guid journalEntryId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(
        CreateManualJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> UpdateManualJournalEntryDraftAsync(
        UpdateManualJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(
        Guid journalEntryId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult> CancelManualJournalEntryDraftAsync(
        Guid journalEntryId,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<PostingResult>> ReverseJournalEntryAsync(
        ReverseJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(
        CancellationToken cancellationToken = default);

    Task<AccountingResult> SetCutoverDateAsync(
        SetCutoverDateInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(
        CancellationToken cancellationToken = default);

    Task<AccountingResult<Guid>> PostOpeningBalancesAsync(
        PostOpeningBalancesInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(
        CancellationToken cancellationToken = default);

    Task<AccountingResult> RemapAccountAsync(
        RemapAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(
        AccountLedgerCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(
        TrialBalanceCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(
        PurchaseDiscountReportCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(
        IncomeStatementCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(
        BalanceSheetCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(
        CashFlowStatementCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken = default);
}
