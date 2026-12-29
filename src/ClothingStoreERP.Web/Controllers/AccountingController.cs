using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Web.Authentication;
using System.Security.Claims;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Web.Models;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Controllers;

[Authorize]
public sealed class AccountingController : Controller
{
    private const int MaxReferenceLookupPages = 20;

    private readonly IAccountingUseCases _accounting;
    private readonly ISalesUseCases _sales;
    private readonly IPurchasingUseCases _purchasing;
    private readonly IInventoryUseCases _inventory;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public AccountingController(
        IAccountingUseCases accounting,
        ISalesUseCases sales,
        IPurchasingUseCases purchasing,
        IInventoryUseCases inventory,
        IStringLocalizer<SharedResource> localizer)
    {
        ArgumentNullException.ThrowIfNull(accounting);
        ArgumentNullException.ThrowIfNull(sales);
        ArgumentNullException.ThrowIfNull(purchasing);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(localizer);

        _accounting = accounting;
        _sales = sales;
        _purchasing = purchasing;
        _inventory = inventory;
        _localizer = localizer;
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public IActionResult Index() => RedirectToAction(nameof(Accounts));

    // --- 1. Chart of Accounts ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> Accounts(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.GetAccountsAsync(includeInactive, cancellationToken);
        var model = new ChartOfAccountsViewModel { IncludeInactive = includeInactive };

        if (result.Succeeded && result.Value is not null)
        {
            model.Rows = BuildAccountHierarchyRows(result.Value);
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> CreateAccount(Guid? parentAccountId = null, CancellationToken cancellationToken = default)
    {
        var model = new AccountFormViewModel
        {
            ParentAccountId = parentAccountId,
            IsPostable = true,
            ParentOptions = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: false, cancellationToken)
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> CreateAccount(AccountFormViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!ModelState.IsValid)
        {
            model.ParentOptions = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: false, cancellationToken);
            return View(model);
        }

        var result = await _accounting.CreateAccountAsync(
            new CreateAccountInput(
                model.Code,
                model.NameEn,
                model.NameAr,
                model.AccountType,
                model.NormalBalance,
                model.IsPostable,
                model.ParentAccountId,
                model.Description),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountCreated"].Value;
            return RedirectToAction(nameof(Accounts));
        }

        AddAccountingErrors(result.Errors);
        model.ParentOptions = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: false, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> EditAccount(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.GetAccountAsync(id, cancellationToken);
        if (result.Outcome == AccountingOutcome.NotFound || result.Value is null)
        {
            return NotFound();
        }

        if (!result.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(Accounts));
        }

        var account = result.Value;
        var parentOptions = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: false, cancellationToken);
        return View(new AccountFormViewModel
        {
            Id = account.Id,
            Code = account.Code,
            NameEn = account.NameEn,
            NameAr = account.NameAr,
            AccountType = account.AccountType,
            NormalBalance = account.NormalBalance,
            IsPostable = account.IsPostable,
            ParentAccountId = account.ParentAccountId,
            Description = account.Description,
            IsSystemAccount = account.IsSystemAccount,
            IsActive = account.IsActive,
            HasPostedLines = account.HasPostedLines,
            ParentOptions = parentOptions.Where(o => o.Id != account.Id).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> EditAccount(AccountFormViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!model.Id.HasValue || model.Id.Value == Guid.Empty)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            await PopulateEditAccountMetadataAsync(model, cancellationToken);
            return View(model);
        }

        var result = await _accounting.UpdateAccountDetailsAsync(
            new UpdateAccountDetailsInput(model.Id.Value, model.NameEn, model.NameAr, model.Description),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountUpdated"].Value;
            return RedirectToAction(nameof(EditAccount), new { id = model.Id.Value });
        }

        AddAccountingErrors(result.Errors);
        await PopulateEditAccountMetadataAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> ChangeAccountCode(ChangeAccountCodeViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.AccountId == Guid.Empty)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = _localizer["Accounting_Error_InvalidAccountCode"].Value;
            return RedirectToAction(nameof(EditAccount), new { id = model.AccountId });
        }

        var result = await _accounting.ChangeAccountCodeAsync(
            new ChangeAccountCodeInput(model.AccountId, model.NewCode),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountCodeChanged"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(EditAccount), new { id = model.AccountId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> ReclassifyAccount(ReclassifyAccountViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.AccountId == Guid.Empty)
        {
            return NotFound();
        }

        var result = await _accounting.ReclassifyAccountAsync(
            new ReclassifyAccountInput(
                model.AccountId,
                model.NewAccountType,
                model.NewNormalBalance,
                model.NewIsPostable,
                model.NewParentAccountId),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountReclassified"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(EditAccount), new { id = model.AccountId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> DeactivateAccount(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.DeactivateAccountAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountDeactivated"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Accounts), new { includeInactive = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingAccounts)]
    public async Task<IActionResult> ActivateAccount(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.ActivateAccountAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_AccountActivated"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Accounts), new { includeInactive = true });
    }

    // --- 2. Journal Entries List ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> JournalEntries(JournalEntrySearchViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var pageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        var pageSize = model.PageSize <= 0
            ? AccountingDefaults.DefaultPageSize
            : Math.Min(model.PageSize, AccountingDefaults.MaxPageSize);

        var result = await _accounting.SearchJournalEntriesAsync(
            new JournalEntrySearchCriteria(
                model.FromDate,
                model.ToDate,
                model.Status,
                model.EntryType,
                model.SourceModule,
                model.EntryNumber,
                model.SourceDocumentNumber,
                pageNumber,
                pageSize),
            cancellationToken);

        model.PageNumber = pageNumber;
        model.PageSize = pageSize;
        if (result.Succeeded && result.Value is not null)
        {
            model.Results = result.Value;
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    // --- 3. Manual Journal Entry Creation / Edit (Draft -> Posted) ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> CreateJournalEntry(CancellationToken cancellationToken = default)
    {
        var settings = await _accounting.GetSettingsAsync(cancellationToken);
        var model = new ManualJournalEntryFormViewModel
        {
            EntryDate = DateOnly.FromDateTime(DateTime.Today),
            CutoverDate = settings.Succeeded ? settings.Value?.CutoverDate : null,
            Accounts = await LoadAccountOptionsAsync(includeInactive: false, postableOnly: true, cancellationToken)
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> CreateJournalEntry(ManualJournalEntryFormViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Lines ??= [];

        if (!ModelState.IsValid)
        {
            await PopulateJournalFormLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var lines = model.Lines
            .Where(l => (l.AccountId.HasValue && l.AccountId.Value != Guid.Empty) || l.Debit != 0m || l.Credit != 0m)
            .Select(l => new JournalEntryLineInput(l.AccountId ?? Guid.Empty, l.Debit, l.Credit, l.Description, l.CustomerId, l.SupplierId))
            .ToList();

        var result = await _accounting.CreateManualJournalEntryDraftAsync(
            new CreateManualJournalEntryInput(model.EntryDate, model.Description, lines, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_JournalDraftCreated"].Value;
            return RedirectToAction(nameof(JournalEntryDetails), new { id = result.Value });
        }

        AddAccountingErrors(result.Errors);
        await PopulateJournalFormLookupsAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> EditJournalEntry(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.GetJournalEntryAsync(id, cancellationToken);
        if (result.Outcome == AccountingOutcome.NotFound || result.Value is null)
        {
            return NotFound();
        }

        var entry = result.Value;
        // Posted or automatic entries are immutable — redirect to read-only details.
        if (entry.EntryType != JournalEntryType.Manual || entry.Status != JournalEntryStatus.Draft)
        {
            TempData["Error"] = _localizer["Accounting_Error_JournalEntryNotEditableDraft"].Value;
            return RedirectToAction(nameof(JournalEntryDetails), new { id });
        }

        var settings = await _accounting.GetSettingsAsync(cancellationToken);
        return View(new ManualJournalEntryFormViewModel
        {
            Id = entry.Id,
            EntryDate = entry.EntryDate,
            Description = entry.Description,
            Notes = entry.Notes,
            CutoverDate = settings.Succeeded ? settings.Value?.CutoverDate : null,
            Lines = entry.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new ManualJournalEntryLineViewModel
                {
                    AccountId = l.AccountId,
                    Debit = l.Debit,
                    Credit = l.Credit,
                    Description = l.Description,
                    CustomerId = l.CustomerId,
                    SupplierId = l.SupplierId
                })
                .ToList(),
            Accounts = await LoadAccountOptionsAsync(includeInactive: false, postableOnly: true, cancellationToken)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> EditJournalEntry(ManualJournalEntryFormViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!model.Id.HasValue || model.Id.Value == Guid.Empty)
        {
            return NotFound();
        }

        model.Lines ??= [];
        if (!ModelState.IsValid)
        {
            await PopulateJournalFormLookupsAsync(model, cancellationToken);
            return View(model);
        }

        var lines = model.Lines
            .Where(l => (l.AccountId.HasValue && l.AccountId.Value != Guid.Empty) || l.Debit != 0m || l.Credit != 0m)
            .Select(l => new JournalEntryLineInput(l.AccountId ?? Guid.Empty, l.Debit, l.Credit, l.Description, l.CustomerId, l.SupplierId))
            .ToList();

        var result = await _accounting.UpdateManualJournalEntryDraftAsync(
            new UpdateManualJournalEntryInput(model.Id.Value, model.EntryDate, model.Description, lines, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_JournalDraftUpdated"].Value;
            return RedirectToAction(nameof(JournalEntryDetails), new { id = model.Id.Value });
        }

        AddAccountingErrors(result.Errors);
        await PopulateJournalFormLookupsAsync(model, cancellationToken);
        return View(model);
    }

    // --- 4. Journal Entry Details, Post, Cancel Draft, Reverse Posted ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> JournalEntryDetails(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.GetJournalEntryAsync(id, cancellationToken);
        if (result.Outcome == AccountingOutcome.NotFound || result.Value is null)
        {
            return NotFound();
        }

        if (!result.Succeeded)
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
            return RedirectToAction(nameof(JournalEntries));
        }

        var entry = result.Value;
        var accountsResult = await _accounting.GetAccountsAsync(includeInactive: true, cancellationToken);
        var accountNamesAr = accountsResult.Succeeded && accountsResult.Value is not null
            ? accountsResult.Value.ToDictionary(a => a.Id, a => a.NameAr)
            : new Dictionary<Guid, string>();

        return View(new JournalEntryDetailsViewModel
        {
            Entry = entry,
            SourceLink = ResolveSourceDocumentLink(entry),
            AccountNamesAr = accountNamesAr,
            Reversal = new ReverseJournalEntryViewModel
            {
                OriginalJournalEntryId = entry.Id,
                ReversalDate = DateOnly.FromDateTime(DateTime.Today)
            }
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> PostJournalEntry(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.PostManualJournalEntryDraftAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = string.Format(
                _localizer["Accounting_JournalPosted"].Value,
                result.Value ?? string.Empty);
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(JournalEntryDetails), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> CancelJournalEntry(Guid id, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.CancelManualJournalEntryDraftAsync(id, GetCurrentUserId(), cancellationToken);
        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_JournalDraftCancelled"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(JournalEntryDetails), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingJournals)]
    public async Task<IActionResult> ReverseJournalEntry(ReverseJournalEntryViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.OriginalJournalEntryId == Guid.Empty)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
            TempData["Error"] = firstError ?? _localizer["Accounting_Error_ReversalReasonRequired"].Value;
            return RedirectToAction(nameof(JournalEntryDetails), new { id = model.OriginalJournalEntryId });
        }

        var result = await _accounting.ReverseJournalEntryAsync(
            new ReverseJournalEntryInput(
                model.OriginalJournalEntryId,
                model.ReversalDate,
                model.ReversalReason,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded && result.Value?.Succeeded == true)
        {
            TempData["Success"] = string.Format(
                _localizer["Accounting_JournalReversed"].Value,
                result.Value.EntryNumber ?? string.Empty);
            if (result.Value.JournalEntryId.HasValue)
            {
                return RedirectToAction(nameof(JournalEntryDetails), new { id = result.Value.JournalEntryId.Value });
            }
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(JournalEntryDetails), new { id = model.OriginalJournalEntryId });
    }

    // --- 5. Account Ledger ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsAccountLedger)]
    public async Task<IActionResult> AccountLedger(AccountLedgerViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (model.FromDate == default)
        {
            model.FromDate = new DateOnly(today.Year, 1, 1);
        }

        if (model.ToDate == default)
        {
            model.ToDate = today;
        }

        model.PageNumber = model.PageNumber < 1 ? 1 : model.PageNumber;
        model.PageSize = model.PageSize <= 0
            ? AccountingDefaults.DefaultPageSize
            : Math.Min(model.PageSize, AccountingDefaults.MaxPageSize);
        model.Accounts = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: true, cancellationToken);

        if (model.AccountId.HasValue && model.AccountId.Value != Guid.Empty)
        {
            var result = await _accounting.GetAccountLedgerAsync(
                new AccountLedgerCriteria(
                    model.AccountId.Value,
                    model.FromDate,
                    model.ToDate,
                    model.CustomerId,
                    model.SupplierId,
                    model.PageNumber,
                    model.PageSize),
                cancellationToken);

            if (result.Succeeded && result.Value is not null)
            {
                model.Result = result.Value;
            }
            else
            {
                AddAccountingErrors(result.Errors);
            }
        }

        return View(model);
    }

    // --- 6. Trial Balance ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsTrialBalance)]
    public async Task<IActionResult> TrialBalance(TrialBalanceViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (model.FromDate == default)
        {
            model.FromDate = new DateOnly(today.Year, 1, 1);
        }

        if (model.ToDate == default)
        {
            model.ToDate = today;
        }

        var result = await _accounting.GetTrialBalanceAsync(
            new TrialBalanceCriteria(model.FromDate, model.ToDate, model.IncludeZeroBalances),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    // --- 9. Phase 10 Financial Reports (Read-Only, GL-Only) ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsIncomeStatement)]
    public async Task<IActionResult> IncomeStatement(IncomeStatementViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (model.FromDate == default)
        {
            model.FromDate = new DateOnly(today.Year, 1, 1);
        }

        if (model.ToDate == default)
        {
            model.ToDate = today;
        }

        var result = await _accounting.GetIncomeStatementAsync(
            new IncomeStatementCriteria(model.FromDate, model.ToDate, model.IncludeZeroBalances),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsBalanceSheet)]
    public async Task<IActionResult> BalanceSheet(BalanceSheetViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.AsOfDate == default)
        {
            model.AsOfDate = DateOnly.FromDateTime(DateTime.Today);
        }

        var result = await _accounting.GetBalanceSheetAsync(
            new BalanceSheetCriteria(model.AsOfDate, model.IncludeZeroBalances),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsCashFlow)]
    public async Task<IActionResult> CashFlowStatement(CashFlowStatementViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (model.FromDate == default)
        {
            model.FromDate = new DateOnly(today.Year, 1, 1);
        }

        if (model.ToDate == default)
        {
            model.ToDate = today;
        }

        var result = await _accounting.GetCashFlowStatementAsync(
            new CashFlowStatementCriteria(model.FromDate, model.ToDate),
            cancellationToken);

        if (result.Succeeded && result.Value is not null)
        {
            model.Result = result.Value;
        }
        else
        {
            AddAccountingErrors(result.Errors);
        }

        return View(model);
    }

    private async Task<FinancialReportPeriodWarningDto> BuildPeriodWarningFromPeriodsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var periodsResult = await _accounting.GetPeriodsAsync(null, cancellationToken);
        if (!periodsResult.Succeeded || periodsResult.Value is null)
        {
            return FinancialReportPeriodWarningDto.None;
        }

        var hasOpen = false;
        var hasReopened = false;
        var labels = new List<string>();

        foreach (var period in periodsResult.Value
                     .Where(p => p.Month.HasValue && p.StartDate <= toDate && p.EndDate >= fromDate)
                     .OrderBy(p => p.FiscalYear)
                     .ThenBy(p => p.Month))
        {
            var isOpen = period.Status == AccountingPeriodStatus.Open;
            var isReopened = period.ReopenedAtUtc.HasValue;
            if (isOpen || isReopened)
            {
                if (isOpen) hasOpen = true;
                if (isReopened) hasReopened = true;
                labels.Add($"{period.FiscalYear:D4}-{period.Month!.Value:D2}");
            }
        }

        return hasOpen || hasReopened
            ? new FinancialReportPeriodWarningDto(hasOpen, hasReopened, labels)
            : FinancialReportPeriodWarningDto.None;
    }

    // --- 7. Accounting Periods ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingPeriods)]
    public async Task<IActionResult> Periods(int? fiscalYear = null, Guid? auditPeriodId = null, CancellationToken cancellationToken = default)
    {
        var allResult = await _accounting.GetPeriodsAsync(null, cancellationToken);
        var allPeriods = allResult.Succeeded && allResult.Value is not null ? allResult.Value : [];
        if (!allResult.Succeeded)
        {
            AddAccountingErrors(allResult.Errors);
        }

        var years = allPeriods
            .Select(p => p.FiscalYear)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

        var selectedYear = fiscalYear
            ?? (years.Count > 0 ? years[0] : DateTime.Today.Year);

        var yearPeriods = allPeriods
            .Where(p => p.FiscalYear == selectedYear)
            .OrderBy(p => p.Month.HasValue ? 1 : 0)
            .ThenBy(p => p.Month ?? 0)
            .ToList();

        IReadOnlyList<AccountingPeriodAuditLogDto> auditLogs = [];
        if (auditPeriodId.HasValue && auditPeriodId.Value != Guid.Empty)
        {
            var logsResult = await _accounting.GetPeriodAuditLogsAsync(auditPeriodId.Value, cancellationToken);
            if (logsResult.Succeeded && logsResult.Value is not null)
            {
                auditLogs = logsResult.Value;
            }
            else
            {
                AddAccountingErrors(logsResult.Errors);
            }
        }

        return View(new AccountingPeriodsViewModel
        {
            FiscalYear = selectedYear,
            NewFiscalYear = years.Count > 0 ? years[0] + 1 : DateTime.Today.Year,
            SelectedPeriodId = auditPeriodId,
            Periods = yearPeriods,
            AuditLogs = auditLogs,
            AvailableFiscalYears = years
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingPeriods)]
    public async Task<IActionResult> CreateFiscalYearPeriods(int newFiscalYear, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.CreateFiscalYearPeriodsAsync(
            new CreateFiscalYearPeriodsInput(newFiscalYear),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = string.Format(
                _localizer["Accounting_FiscalYearCreated"].Value,
                newFiscalYear);
            return RedirectToAction(nameof(Periods), new { fiscalYear = newFiscalYear });
        }

        TempData["Error"] = LocalizeFirstError(result.Errors);
        return RedirectToAction(nameof(Periods));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingPeriods)]
    public async Task<IActionResult> ClosePeriod(ClosePeriodViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.PeriodId == Guid.Empty)
        {
            return NotFound();
        }

        var result = await _accounting.ClosePeriodAsync(
            new ClosePeriodInput(model.PeriodId, model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_PeriodClosed"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Periods), new { fiscalYear = model.FiscalYear > 0 ? (int?)model.FiscalYear : null, auditPeriodId = model.PeriodId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingPeriods)]
    public async Task<IActionResult> ReopenPeriod(ReopenPeriodViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.PeriodId == Guid.Empty)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
            TempData["Error"] = firstError ?? _localizer["Accounting_Error_ReopenReasonRequired"].Value;
            return RedirectToAction(nameof(Periods), new { fiscalYear = model.FiscalYear > 0 ? (int?)model.FiscalYear : null, auditPeriodId = model.PeriodId });
        }

        var result = await _accounting.ReopenPeriodAsync(
            new ReopenPeriodInput(model.PeriodId, model.Reason),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_PeriodReopened"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(Periods), new { fiscalYear = model.FiscalYear > 0 ? (int?)model.FiscalYear : null, auditPeriodId = model.PeriodId });
    }

    // --- 8. Opening Balances ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.AccountingOpeningBalances)]
    public async Task<IActionResult> OpeningBalances(CancellationToken cancellationToken = default)
    {
        var model = new OpeningBalancesViewModel();
        await PopulateOpeningBalancesViewModelAsync(model, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingOpeningBalances)]
    public async Task<IActionResult> SetCutoverDate(DateOnly cutoverDateInput, CancellationToken cancellationToken = default)
    {
        var result = await _accounting.SetCutoverDateAsync(
            new SetCutoverDateInput(cutoverDateInput),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_CutoverDateSaved"].Value;
        }
        else
        {
            TempData["Error"] = LocalizeFirstError(result.Errors);
        }

        return RedirectToAction(nameof(OpeningBalances));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasScreenPermission(ScreenPermissions.AccountingOpeningBalances)]
    public async Task<IActionResult> PostOpeningBalances(OpeningBalancesViewModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Lines ??= [];

        if (!ModelState.IsValid)
        {
            await PopulateOpeningBalancesViewModelAsync(model, cancellationToken);
            return View(nameof(OpeningBalances), model);
        }

        var activeLines = model.Lines
            .Where(l => (l.AccountId.HasValue && l.AccountId.Value != Guid.Empty)
                        || !string.IsNullOrWhiteSpace(l.MappingKey)
                        || l.Debit != 0m
                        || l.Credit != 0m
                        || l.ReferenceEntityId.HasValue)
            .Select(l => new AccountingOpeningBalanceLineInput(
                l.AccountId.HasValue && l.AccountId.Value != Guid.Empty ? l.AccountId : null,
                string.IsNullOrWhiteSpace(l.MappingKey) ? null : l.MappingKey.Trim(),
                l.Debit,
                l.Credit,
                l.SubledgerType,
                l.ReferenceEntityId.HasValue && l.ReferenceEntityId.Value != Guid.Empty ? l.ReferenceEntityId : null,
                l.Description))
            .ToList();

        var result = await _accounting.PostOpeningBalancesAsync(
            new PostOpeningBalancesInput(
                model.PostCutoverDate,
                model.Description,
                activeLines,
                model.Notes),
            GetCurrentUserId(),
            cancellationToken);

        if (result.Succeeded)
        {
            TempData["Success"] = _localizer["Accounting_OpeningBalancesPosted"].Value;
            return RedirectToAction(nameof(OpeningBalances));
        }

        AddAccountingErrors(result.Errors);
        await PopulateOpeningBalancesViewModelAsync(model, cancellationToken);
        return View(nameof(OpeningBalances), model);
    }

    // --- 9. Subledger Reconciliation (Read-Only, Defaults to Today) ---

    [HttpGet]
    [HasScreenPermission(ScreenPermissions.ReportsReconciliation)]
    public async Task<IActionResult> Reconciliation(DateOnly? asOfDate = null, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var rawAsOfDate = Request?.Query["asOfDate"].ToString();
        var invalidDateFallback = !string.IsNullOrWhiteSpace(rawAsOfDate) && !asOfDate.HasValue;
        if (invalidDateFallback)
        {
            ModelState.Remove(nameof(asOfDate));
        }

        var selectedDate = asOfDate ?? today;

        var model = new SubledgerReconciliationViewModel
        {
            AsOfDate = selectedDate,
            Today = today,
            InvalidDateFallbackUsed = invalidDateFallback
        };

        var settingsResult = await _accounting.GetSettingsAsync(cancellationToken);
        if (settingsResult.Succeeded && settingsResult.Value is not null)
        {
            model.Settings = settingsResult.Value;
        }
        else if (settingsResult.Outcome != AccountingOutcome.NotFound)
        {
            AddAccountingErrors(settingsResult.Errors);
        }

        var reconciliationResult = await _accounting.GetSubledgerReconciliationAsync(selectedDate, cancellationToken);
        if (reconciliationResult.Succeeded && reconciliationResult.Value is not null)
        {
            model.Reconciliation = reconciliationResult.Value;
        }
        else
        {
            AddAccountingErrors(reconciliationResult.Errors);
        }

        var accountsResult = await _accounting.GetAccountsAsync(includeInactive: true, cancellationToken);
        if (accountsResult.Succeeded && accountsResult.Value is not null)
        {
            model.AccountIdsByCode = accountsResult.Value
                .Where(a => !string.IsNullOrWhiteSpace(a.Code))
                .GroupBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        }

        return View(model);
    }

    // --- Helpers ---

    public static SourceDocumentLinkViewModel? ResolveSourceDocumentLink(JournalEntryDetailsDto entry)
    {
        if (!entry.SourceDocumentId.HasValue || entry.SourceDocumentId.Value == Guid.Empty)
        {
            return null;
        }

        return (entry.SourceModule, entry.SourceDocumentType) switch
        {
            ("Purchasing", "PurchaseInvoice") => new SourceDocumentLinkViewModel(
                "Purchasing", "InvoiceDetails", entry.SourceDocumentId.Value, entry.SourceDocumentNumber ?? entry.SourceDocumentType),
            ("Purchasing", "PurchaseReturn") => new SourceDocumentLinkViewModel(
                "Purchasing", "ReturnDetails", entry.SourceDocumentId.Value, entry.SourceDocumentNumber ?? entry.SourceDocumentType),
            ("Sales", "SalesInvoice") => new SourceDocumentLinkViewModel(
                "Sales", "InvoiceDetails", entry.SourceDocumentId.Value, entry.SourceDocumentNumber ?? entry.SourceDocumentType),
            ("Sales", "SalesReturn") => new SourceDocumentLinkViewModel(
                "Sales", "ReturnDetails", entry.SourceDocumentId.Value, entry.SourceDocumentNumber ?? entry.SourceDocumentType),
            _ => null
        };
    }

    public static IReadOnlyList<ChartOfAccountsRowViewModel> BuildAccountHierarchyRows(IReadOnlyList<AccountDto> accounts)
    {
        var byParent = accounts
            .GroupBy(a => a.ParentAccountId)
            .ToDictionary(
                g => g.Key ?? Guid.Empty,
                g => g.OrderBy(a => a.Code, StringComparer.Ordinal).ToList());

        var rows = new List<ChartOfAccountsRowViewModel>(accounts.Count);
        var visited = new HashSet<Guid>();

        void Visit(Guid parentKey, int depth)
        {
            if (!byParent.TryGetValue(parentKey, out var children))
            {
                return;
            }

            foreach (var child in children)
            {
                if (!visited.Add(child.Id))
                {
                    continue;
                }

                rows.Add(new ChartOfAccountsRowViewModel { Account = child, Depth = depth });
                Visit(child.Id, depth + 1);
            }
        }

        Visit(Guid.Empty, 0);

        // Append any orphans whose parent was filtered out (e.g., inactive parent hidden).
        foreach (var remaining in accounts.Where(a => !visited.Contains(a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal))
        {
            rows.Add(new ChartOfAccountsRowViewModel { Account = remaining, Depth = 0 });
        }

        return rows;
    }

    private async Task<IReadOnlyList<AccountSelectOptionViewModel>> LoadAccountOptionsAsync(
        bool includeInactive,
        bool postableOnly,
        CancellationToken cancellationToken)
    {
        var result = await _accounting.GetAccountsAsync(includeInactive, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            return [];
        }

        return result.Value
            .Where(a => !postableOnly || a.IsPostable)
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => new AccountSelectOptionViewModel(
                a.Id, a.Code, a.NameEn, a.NameAr, a.AccountType, a.IsPostable, a.IsActive))
            .ToList();
    }

    private async Task PopulateEditAccountMetadataAsync(AccountFormViewModel model, CancellationToken cancellationToken)
    {
        if (model.Id.HasValue)
        {
            var existing = await _accounting.GetAccountAsync(model.Id.Value, cancellationToken);
            if (existing.Succeeded && existing.Value is not null)
            {
                model.Code = existing.Value.Code;
                model.AccountType = existing.Value.AccountType;
                model.NormalBalance = existing.Value.NormalBalance;
                model.IsPostable = existing.Value.IsPostable;
                model.ParentAccountId = existing.Value.ParentAccountId;
                model.IsSystemAccount = existing.Value.IsSystemAccount;
                model.IsActive = existing.Value.IsActive;
                model.HasPostedLines = existing.Value.HasPostedLines;
            }
        }

        var parentOptions = await LoadAccountOptionsAsync(includeInactive: true, postableOnly: false, cancellationToken);
        model.ParentOptions = parentOptions.Where(o => o.Id != model.Id).ToList();
    }

    private async Task PopulateJournalFormLookupsAsync(ManualJournalEntryFormViewModel model, CancellationToken cancellationToken)
    {
        var settings = await _accounting.GetSettingsAsync(cancellationToken);
        model.CutoverDate = settings.Succeeded ? settings.Value?.CutoverDate : null;
        model.Accounts = await LoadAccountOptionsAsync(includeInactive: false, postableOnly: true, cancellationToken);
        if (model.Lines.Count == 0)
        {
            model.Lines = [new(), new()];
        }
    }

    private async Task PopulateOpeningBalancesViewModelAsync(OpeningBalancesViewModel model, CancellationToken cancellationToken)
    {
        var settingsResult = await _accounting.GetSettingsAsync(cancellationToken);
        if (settingsResult.Succeeded && settingsResult.Value is not null)
        {
            model.Settings = settingsResult.Value;
            if (settingsResult.Value.CutoverDate.HasValue)
            {
                model.CutoverDateInput = settingsResult.Value.CutoverDate.Value;
                model.PostCutoverDate = settingsResult.Value.CutoverDate.Value;
            }
        }
        else if (settingsResult.Outcome != AccountingOutcome.NotFound)
        {
            AddAccountingErrors(settingsResult.Errors);
        }

        var recordsResult = await _accounting.GetOpeningBalanceRecordsAsync(cancellationToken);
        if (recordsResult.Succeeded && recordsResult.Value is not null)
        {
            model.Records = recordsResult.Value;
        }
        else if (recordsResult.Outcome != AccountingOutcome.NotFound)
        {
            AddAccountingErrors(recordsResult.Errors);
        }

        var mappingsResult = await _accounting.GetAccountMappingsAsync(cancellationToken);
        if (mappingsResult.Succeeded && mappingsResult.Value is not null)
        {
            model.Mappings = mappingsResult.Value;
        }

        var subledgerByAccount = new Dictionary<Guid, OpeningBalanceSubledgerType>();
        foreach (var mapping in model.Mappings)
        {
            var subledgerType = AccountingUseCases.ResolveOpeningBalanceSubledgerType(mapping.MappingKey);
            if (subledgerType != OpeningBalanceSubledgerType.GeneralLedger)
            {
                subledgerByAccount[mapping.AccountId] = subledgerType;
            }
        }

        model.AccountSubledgerTypes = subledgerByAccount;

        model.Accounts = (await LoadAccountOptionsAsync(includeInactive: false, postableOnly: true, cancellationToken))
            .Where(a => AccountingUseCases.IsBalanceSheetAccountType(a.AccountType))
            .ToList();

        var asOfDate = model.Settings?.CutoverDate ?? DateOnly.FromDateTime(DateTime.Today);
        var reconciliationResult = await _accounting.GetSubledgerReconciliationAsync(asOfDate, cancellationToken);
        if (reconciliationResult.Succeeded && reconciliationResult.Value is not null)
        {
            model.Reconciliation = reconciliationResult.Value;
        }

        await PopulateReferenceEntityLookupsAsync(model, cancellationToken);

        if (model.Lines.Count == 0)
        {
            model.Lines = [new(), new()];
        }
    }

    private async Task PopulateReferenceEntityLookupsAsync(
        OpeningBalancesViewModel model,
        CancellationToken cancellationToken)
    {
        var inactiveTag = _localizer["Common_Inactive"].Value;
        var displayNames = new Dictionary<Guid, string>();
        var truncated = false;

        var customers = new List<ReferenceEntityOptionViewModel>();
        for (var page = 1; page <= MaxReferenceLookupPages; page++)
        {
            var pageResult = await _sales.SearchCustomersAsync(
                new CustomerSearchCriteria(null, null, page, SalesDefaults.MaxPageSize),
                cancellationToken);
            if (pageResult.Outcome != SalesOutcome.Succeeded || pageResult.Value is null)
            {
                break;
            }

            foreach (var c in pageResult.Value.Items)
            {
                var label = c.IsActive ? c.Name : $"{c.Name} ({inactiveTag})";
                customers.Add(new ReferenceEntityOptionViewModel(c.Id, label, c.IsActive));
                displayNames[c.Id] = label;
            }

            if (page * SalesDefaults.MaxPageSize >= pageResult.Value.TotalCount || pageResult.Value.Items.Count == 0)
            {
                break;
            }

            if (page == MaxReferenceLookupPages && page * SalesDefaults.MaxPageSize < pageResult.Value.TotalCount)
            {
                truncated = true;
            }
        }

        var suppliers = new List<ReferenceEntityOptionViewModel>();
        for (var page = 1; page <= MaxReferenceLookupPages; page++)
        {
            var pageResult = await _purchasing.SearchSuppliersAsync(
                new SupplierSearchCriteria(null, null, page, PurchasingDefaults.MaxPageSize),
                cancellationToken);
            if (pageResult.Outcome != PurchasingOutcome.Succeeded || pageResult.Value is null)
            {
                break;
            }

            foreach (var s in pageResult.Value.Items)
            {
                var label = s.IsActive ? s.Name : $"{s.Name} ({inactiveTag})";
                suppliers.Add(new ReferenceEntityOptionViewModel(s.Id, label, s.IsActive));
                displayNames[s.Id] = label;
            }

            if (page * PurchasingDefaults.MaxPageSize >= pageResult.Value.TotalCount || pageResult.Value.Items.Count == 0)
            {
                break;
            }

            if (page == MaxReferenceLookupPages && page * PurchasingDefaults.MaxPageSize < pageResult.Value.TotalCount)
            {
                truncated = true;
            }
        }

        var warehouses = new List<ReferenceEntityOptionViewModel>();
        var defaultWarehouseResult = await _inventory.GetDefaultWarehouseAsync(cancellationToken);
        if (defaultWarehouseResult.Outcome == InventoryOutcome.Succeeded && defaultWarehouseResult.Value is not null)
        {
            var wh = defaultWarehouseResult.Value;
            var label = $"{wh.Name} ({wh.Code})";
            warehouses.Add(new ReferenceEntityOptionViewModel(wh.Id, label, wh.IsActive));
            displayNames[wh.Id] = label;
            model.DefaultWarehouseMissing = false;
        }
        else
        {
            model.DefaultWarehouseMissing = true;
        }

        model.CustomerOptions = customers;
        model.SupplierOptions = suppliers;
        model.WarehouseOptions = warehouses;
        model.ReferenceLookupsTruncated = truncated;
        model.ReferenceEntityDisplayNames = displayNames;
    }

    private string GetCurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private void AddAccountingErrors(IReadOnlyList<AccountingError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            ModelState.AddModelError(string.Empty, _localizer["Accounting_Error_Generic"].Value);
            return;
        }

        foreach (var error in errors)
        {
            var message = LocalizeError(error);
            ModelState.AddModelError(error.Field ?? string.Empty, message);
        }
    }

    private string LocalizeFirstError(IReadOnlyList<AccountingError>? errors)
    {
        if (errors is null || errors.Count == 0)
        {
            return _localizer["Accounting_Error_Generic"].Value;
        }

        return LocalizeError(errors[0]);
    }

    private string LocalizeError(AccountingError error)
    {
        var key = $"Accounting_Error_{error.Code}";
        var localized = _localizer[key];
        if (!localized.ResourceNotFound)
        {
            return localized.Value;
        }

        return !string.IsNullOrWhiteSpace(error.Message)
            ? error.Message
            : _localizer["Accounting_Error_Generic"].Value;
    }
}
