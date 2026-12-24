using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Web.Resources;

namespace ClothingStoreERP.Web.Models;

// --- Shared Select Option ---

public sealed record AccountSelectOptionViewModel(
    Guid Id,
    string Code,
    string NameEn,
    string NameAr,
    AccountType AccountType,
    bool IsPostable,
    bool IsActive)
{
    public string DisplayLabel(bool isArabic) =>
        $"{Code} — {(isArabic ? NameAr : NameEn)}";
}

// --- 1. Chart of Accounts ---

public sealed class ChartOfAccountsRowViewModel
{
    public required AccountDto Account { get; init; }
    public int Depth { get; init; }
}

public sealed class ChartOfAccountsViewModel
{
    public bool IncludeInactive { get; set; }
    public IReadOnlyList<ChartOfAccountsRowViewModel> Rows { get; set; } = [];
    public int TotalCount => Rows.Count;
    public int PostableCount => Rows.Count(r => r.Account.IsPostable);
    public int InactiveCount => Rows.Count(r => !r.Account.IsActive);
}

public sealed class AccountFormViewModel
{
    public Guid? Id { get; set; }

    [Required]
    [StringLength(Account.CodeMaxLength)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(Account.NameMaxLength)]
    public string NameEn { get; set; } = string.Empty;

    [Required]
    [StringLength(Account.NameMaxLength)]
    public string NameAr { get; set; } = string.Empty;

    public AccountType AccountType { get; set; } = AccountType.Asset;
    public NormalBalance NormalBalance { get; set; } = NormalBalance.Debit;
    public bool IsPostable { get; set; } = true;
    public Guid? ParentAccountId { get; set; }

    [StringLength(Account.DescriptionMaxLength)]
    public string? Description { get; set; }

    public bool IsSystemAccount { get; set; }
    public bool IsActive { get; set; } = true;
    public bool HasPostedLines { get; set; }
    public IReadOnlyList<AccountSelectOptionViewModel> ParentOptions { get; set; } = [];
}

public sealed class ChangeAccountCodeViewModel
{
    [Required]
    public Guid AccountId { get; set; }

    [Required]
    [StringLength(Account.CodeMaxLength)]
    public string NewCode { get; set; } = string.Empty;
}

public sealed class ReclassifyAccountViewModel
{
    [Required]
    public Guid AccountId { get; set; }

    public AccountType NewAccountType { get; set; }
    public NormalBalance NewNormalBalance { get; set; }
    public bool NewIsPostable { get; set; }
    public Guid? NewParentAccountId { get; set; }
}

// --- 2. Journal Entries List ---

public sealed class JournalEntrySearchViewModel
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public JournalEntryStatus? Status { get; set; }
    public JournalEntryType? EntryType { get; set; }
    public string? SourceModule { get; set; }
    public string? EntryNumber { get; set; }
    public string? SourceDocumentNumber { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = AccountingDefaults.DefaultPageSize;
    public PagedResult<JournalEntrySummaryDto> Results { get; set; } =
        new([], 1, AccountingDefaults.DefaultPageSize, 0);
}

// --- 3. Manual Journal Entry Creation / Edit ---

public sealed class ManualJournalEntryLineViewModel
{
    public Guid? AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }

    [StringLength(JournalEntryLine.DescriptionMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_LineDescriptionMaxLength))]
    public string? Description { get; set; }

    public Guid? CustomerId { get; set; }
    public Guid? SupplierId { get; set; }
}

public sealed class ManualJournalEntryFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_EntryDateRequired))]
    public DateOnly EntryDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_DescriptionRequired))]
    [StringLength(JournalEntry.DescriptionMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_DescriptionMaxLength))]
    public string Description { get; set; } = string.Empty;

    [StringLength(JournalEntry.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_NotesMaxLength))]
    public string? Notes { get; set; }

    public List<ManualJournalEntryLineViewModel> Lines { get; set; } =
    [
        new(),
        new()
    ];

    public IReadOnlyList<AccountSelectOptionViewModel> Accounts { get; set; } = [];
    public DateOnly? CutoverDate { get; set; }
}

// --- 4. Journal Entry Details & Reversal ---

public sealed class ReverseJournalEntryViewModel
{
    [Required]
    public Guid OriginalJournalEntryId { get; set; }

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_ReversalDateRequired))]
    public DateOnly ReversalDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [Required(ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_ReversalReasonRequired))]
    [StringLength(JournalEntry.ReversalReasonMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_ReversalReasonMaxLength))]
    public string ReversalReason { get; set; } = string.Empty;

    [StringLength(JournalEntry.NotesMaxLength, ErrorMessageResourceType = typeof(SharedResource), ErrorMessageResourceName = nameof(SharedResource.Accounting_Error_NotesMaxLength))]
    public string? Notes { get; set; }
}

public sealed record SourceDocumentLinkViewModel(
    string Controller,
    string Action,
    Guid DocumentId,
    string Label);

public sealed class JournalEntryDetailsViewModel
{
    public required JournalEntryDetailsDto Entry { get; init; }
    public SourceDocumentLinkViewModel? SourceLink { get; init; }
    public IReadOnlyDictionary<Guid, string> AccountNamesAr { get; init; } = new Dictionary<Guid, string>();
    public ReverseJournalEntryViewModel Reversal { get; init; } = new();
    public bool CanEditOrPost =>
        Entry.EntryType == JournalEntryType.Manual && Entry.Status == JournalEntryStatus.Draft;
    public bool CanReverse =>
        Entry.Status == JournalEntryStatus.Posted && !Entry.IsReversal && !Entry.ReversedByJournalEntryId.HasValue;
}

// --- 5. Account Ledger ---

public sealed class AccountLedgerViewModel
{
    public Guid? AccountId { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? SupplierId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = AccountingDefaults.DefaultPageSize;
    public IReadOnlyList<AccountSelectOptionViewModel> Accounts { get; set; } = [];
    public AccountLedgerResult? Result { get; set; }
}

// --- 6. Trial Balance ---

public sealed class TrialBalanceViewModel
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public bool IncludeZeroBalances { get; set; }
    public TrialBalanceResult? Result { get; set; }
}

// --- 7. Accounting Periods ---

public sealed class AccountingPeriodsViewModel
{
    public int FiscalYear { get; set; } = DateTime.Today.Year;
    public int NewFiscalYear { get; set; } = DateTime.Today.Year;
    public Guid? SelectedPeriodId { get; set; }
    public IReadOnlyList<AccountingPeriodDto> Periods { get; set; } = [];
    public IReadOnlyList<AccountingPeriodAuditLogDto> AuditLogs { get; set; } = [];
    public IReadOnlyList<int> AvailableFiscalYears { get; set; } = [];
}

public sealed class ClosePeriodViewModel
{
    [Required]
    public Guid PeriodId { get; set; }

    public int FiscalYear { get; set; }

    [StringLength(JournalEntry.NotesMaxLength)]
    public string? Notes { get; set; }
}

public sealed class ReopenPeriodViewModel
{
    [Required]
    public Guid PeriodId { get; set; }

    public int FiscalYear { get; set; }

    [Required]
    [StringLength(AccountingPeriod.ReopenReasonMaxLength)]
    public string Reason { get; set; } = string.Empty;
}

// --- 8. Opening Balances ---

public sealed class OpeningBalanceLineFormViewModel
{
    public Guid? AccountId { get; set; }
    public string? MappingKey { get; set; }
    public OpeningBalanceSubledgerType SubledgerType { get; set; } = OpeningBalanceSubledgerType.GeneralLedger;
    public Guid? ReferenceEntityId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }

    [StringLength(JournalEntryLine.DescriptionMaxLength)]
    public string? Description { get; set; }
}

public sealed record ReferenceEntityOptionViewModel(
    Guid Id,
    string Label,
    bool IsActive);

public sealed class OpeningBalancesViewModel
{
    public AccountingSettingsDto? Settings { get; set; }
    public DateOnly CutoverDateInput { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly PostCutoverDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    [StringLength(JournalEntry.DescriptionMaxLength)]
    public string Description { get; set; } = string.Empty;

    [StringLength(JournalEntry.NotesMaxLength)]
    public string? Notes { get; set; }

    public List<OpeningBalanceLineFormViewModel> Lines { get; set; } =
    [
        new(),
        new()
    ];

    public IReadOnlyList<AccountSelectOptionViewModel> Accounts { get; set; } = [];
    public IReadOnlyList<AccountMappingDto> Mappings { get; set; } = [];
    public IReadOnlyDictionary<Guid, OpeningBalanceSubledgerType> AccountSubledgerTypes { get; set; } =
        new Dictionary<Guid, OpeningBalanceSubledgerType>();
    public IReadOnlyList<OpeningBalanceRecordDto> Records { get; set; } = [];
    public SubledgerReconciliationResult? Reconciliation { get; set; }
    public IReadOnlyList<ReferenceEntityOptionViewModel> CustomerOptions { get; set; } = [];
    public IReadOnlyList<ReferenceEntityOptionViewModel> SupplierOptions { get; set; } = [];
    public IReadOnlyList<ReferenceEntityOptionViewModel> WarehouseOptions { get; set; } = [];
    public bool DefaultWarehouseMissing { get; set; }
    public bool ReferenceLookupsTruncated { get; set; }
    public IReadOnlyDictionary<Guid, string> ReferenceEntityDisplayNames { get; set; } =
        new Dictionary<Guid, string>();
    public bool HasExistingRecords => Records.Count > 0;
}

// --- 9. Phase 10 Financial Reports (Read-Only, GL-Only) ---

public sealed class IncomeStatementViewModel
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public bool IncludeZeroBalances { get; set; }
    public IncomeStatementResult? Result { get; set; }
}

public sealed class BalanceSheetViewModel
{
    public DateOnly AsOfDate { get; set; }
    public bool IncludeZeroBalances { get; set; }
    public BalanceSheetResult? Result { get; set; }
}

public sealed class CashFlowStatementViewModel
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public CashFlowStatementResult? Result { get; set; }
}

public sealed class PurchaseDiscountReportViewModel
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public PurchaseDiscountReportResult? Result { get; set; }
    public FinancialReportPeriodWarningDto PeriodWarning { get; set; } = FinancialReportPeriodWarningDto.None;
}

// --- 10. Dedicated Subledger Reconciliation (Read-Only) ---

public sealed class SubledgerReconciliationViewModel
{
    public DateOnly AsOfDate { get; set; }
    public DateOnly Today { get; set; }
    public bool InvalidDateFallbackUsed { get; set; }
    public AccountingSettingsDto? Settings { get; set; }
    public SubledgerReconciliationResult? Reconciliation { get; set; }
    public IReadOnlyDictionary<string, Guid> AccountIdsByCode { get; set; } =
        new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

    public bool IsHistoricalDate => AsOfDate < Today;
    public bool IsFutureDate => AsOfDate > Today;

    public bool HasAvailableItems =>
        Reconciliation is not null && Reconciliation.Items.Any(i => i.SubledgerAvailable);

    public bool HasAnyVariance =>
        Reconciliation is not null && Reconciliation.Items.Any(i => i.SubledgerAvailable && !i.IsReconciled);

    public bool HasAnyUnavailableSubledger =>
        Reconciliation is not null && Reconciliation.Items.Any(i => !i.SubledgerAvailable);
}
