using System.Data.Common;
using System.Linq.Expressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Accounting;

internal sealed class AccountingStore : IAccountingStore
{
    private readonly ApplicationDbContext _dbContext;
    private readonly AccountingPostingEngine _postingEngine;
    private readonly ILogger<AccountingStore> _logger;

    public AccountingStore(
        ApplicationDbContext dbContext,
        AccountingPostingEngine postingEngine,
        ILogger<AccountingStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _postingEngine = postingEngine;
        _logger = logger;
    }

    // --- Chart of Accounts ---

    public async Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(
        bool includeInactive,
        CancellationToken cancellationToken)
    {
        try
        {
            var postedAccountIds = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => _dbContext.JournalEntries.Any(e => e.Id == l.JournalEntryId && e.Status == JournalEntryStatus.Posted))
                .Select(l => l.AccountId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var postedSet = postedAccountIds.ToHashSet();

            var query = _dbContext.Accounts.AsNoTracking();
            if (!includeInactive)
            {
                query = query.Where(a => a.IsActive);
            }

            var accounts = await query
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);

            var result = accounts.Select(a => MapAccount(a, postedSet.Contains(a.Id))).ToList();
            return AccountingResult<IReadOnlyList<AccountDto>>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetAccounts", ex);
            return AccountingResult<IReadOnlyList<AccountDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<AccountDto>> GetAccountAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);

            if (account is null)
            {
                return AccountingResult<AccountDto>.NotFound("AccountNotFound", nameof(accountId));
            }

            var hasPostedLines = await HasPostedLinesAsync(accountId, cancellationToken);
            return AccountingResult<AccountDto>.Success(MapAccount(account, hasPostedLines));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountDto>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetAccount", ex);
            return AccountingResult<AccountDto>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<Guid>> CreateAccountAsync(
        CreateAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var normalizedCode = input.Code.Trim().ToUpperInvariant();
            var codeExists = await _dbContext.Accounts
                .AsNoTracking()
                .AnyAsync(a => EF.Property<string>(a, AccountingModelConstants.NormalizedCodeColumn) == normalizedCode, cancellationToken);

            if (codeExists)
            {
                return AccountingResult<Guid>.Conflict("DuplicateAccountCode", nameof(input.Code), "An account with this code already exists.");
            }

            Account? parent = null;
            if (input.ParentAccountId.HasValue)
            {
                parent = await _dbContext.Accounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == input.ParentAccountId.Value, cancellationToken);

                if (parent is null)
                {
                    return AccountingResult<Guid>.NotFound("ParentAccountNotFound", nameof(input.ParentAccountId));
                }
            }

            var account = Account.Create(
                Guid.NewGuid(),
                input.Code,
                input.NameEn,
                input.NameAr,
                input.AccountType,
                input.NormalBalance,
                input.IsPostable,
                isSystemAccount: false,
                timestampUtc,
                performedByUserId,
                parent?.Id,
                parent?.AccountType,
                parent?.IsPostable,
                input.Description);

            _dbContext.Accounts.Add(account);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return AccountingResult<Guid>.Success(account.Id);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<Guid>.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult<Guid>.Conflict("AccountRuleViolation", message: ex.Message);
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
            {
                return AccountingResult<Guid>.Conflict("DuplicateAccountCode", nameof(input.Code));
            }

            LogFailure("CreateAccount", ex);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("CreateAccount", ex);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> UpdateAccountDetailsAsync(
        UpdateAccountDetailsInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts.FirstOrDefaultAsync(a => a.Id == input.AccountId, cancellationToken);
            if (account is null)
            {
                return AccountingResult.NotFound("AccountNotFound", nameof(input.AccountId));
            }

            account.UpdateDetails(input.NameEn, input.NameAr, input.Description, timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("UpdateAccountDetails", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> ChangeAccountCodeAsync(
        ChangeAccountCodeInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts.FirstOrDefaultAsync(a => a.Id == input.AccountId, cancellationToken);
            if (account is null)
            {
                return AccountingResult.NotFound("AccountNotFound", nameof(input.AccountId));
            }

            var normalizedNewCode = input.NewCode.Trim().ToUpperInvariant();
            var exists = await _dbContext.Accounts
                .AsNoTracking()
                .AnyAsync(
                    a => a.Id != account.Id
                         && EF.Property<string>(a, AccountingModelConstants.NormalizedCodeColumn) == normalizedNewCode,
                    cancellationToken);

            if (exists)
            {
                return AccountingResult.Conflict("DuplicateAccountCode", nameof(input.NewCode));
            }

            var hasPostedLines = await HasPostedLinesAsync(account.Id, cancellationToken);
            account.ChangeCode(input.NewCode, hasPostedLines, timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("AccountRuleViolation", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
            {
                return AccountingResult.Conflict("DuplicateAccountCode", nameof(input.NewCode));
            }

            LogFailure("ChangeAccountCode", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("ChangeAccountCode", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> ReclassifyAccountAsync(
        ReclassifyAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts.FirstOrDefaultAsync(a => a.Id == input.AccountId, cancellationToken);
            if (account is null)
            {
                return AccountingResult.NotFound("AccountNotFound", nameof(input.AccountId));
            }

            Account? parent = null;
            if (input.NewParentAccountId.HasValue)
            {
                parent = await _dbContext.Accounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == input.NewParentAccountId.Value, cancellationToken);

                if (parent is null)
                {
                    return AccountingResult.NotFound("ParentAccountNotFound", nameof(input.NewParentAccountId));
                }

                if (await WouldCreateCycleAsync(account.Id, parent.Id, cancellationToken))
                {
                    return AccountingResult.Conflict("AccountHierarchyCycle", nameof(input.NewParentAccountId));
                }
            }

            var hasPostedLines = await HasPostedLinesAsync(account.Id, cancellationToken);
            var hasChildAccounts = await _dbContext.Accounts
                .AsNoTracking()
                .AnyAsync(a => a.ParentAccountId == account.Id, cancellationToken);
            account.Reclassify(
                input.NewAccountType,
                input.NewNormalBalance,
                input.NewIsPostable,
                parent?.Id,
                parent?.AccountType,
                parent?.IsPostable,
                hasPostedLines,
                timestampUtc,
                performedByUserId,
                hasChildAccounts);

            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("AccountRuleViolation", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("ReclassifyAccount", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> SetAccountActiveAsync(
        Guid accountId,
        bool isActive,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
            if (account is null)
            {
                return AccountingResult.NotFound("AccountNotFound", nameof(accountId));
            }

            if (isActive)
            {
                account.Activate(timestampUtc, performedByUserId);
            }
            else
            {
                var isMapped = !account.IsSystemAccount
                    && await _dbContext.AccountMappings
                        .AsNoTracking()
                        .AnyAsync(m => m.AccountId == accountId, cancellationToken);
                var mappingGuardError = EvaluateDeactivationMappingGuard(account.IsSystemAccount, isMapped);
                if (mappingGuardError is not null)
                {
                    return AccountingResult.Conflict(mappingGuardError.Code, mappingGuardError.Field, mappingGuardError.Message);
                }

                account.Deactivate(timestampUtc, performedByUserId);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("AccountRuleViolation", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("SetAccountActive", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    // --- Accounting Periods ---

    public async Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(
        int? fiscalYear,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.AccountingPeriods.AsNoTracking();
            if (fiscalYear.HasValue)
            {
                query = query.Where(p => p.FiscalYear == fiscalYear.Value);
            }

            var periods = await query
                .OrderByDescending(p => p.FiscalYear)
                .ThenBy(p => p.Month ?? 0)
                .Select(p => new AccountingPeriodDto(
                    p.Id,
                    p.FiscalYear,
                    p.Month,
                    p.ParentAnnualPeriodId,
                    p.StartDate,
                    p.EndDate,
                    p.Status,
                    p.ClosedAtUtc,
                    p.ClosedByUserId,
                    p.ReopenedAtUtc,
                    p.ReopenedByUserId,
                    p.LastReopenReason))
                .ToListAsync(cancellationToken);

            return AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Success(periods);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetPeriods", ex);
            return AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(
        Guid periodId,
        CancellationToken cancellationToken)
    {
        try
        {
            var logs = await _dbContext.AccountingPeriodAuditLogs
                .AsNoTracking()
                .Where(l => l.AccountingPeriodId == periodId)
                .OrderByDescending(l => l.PerformedAtUtc)
                .Select(l => new AccountingPeriodAuditLogDto(
                    l.Id,
                    l.AccountingPeriodId,
                    l.Action,
                    l.Reason,
                    l.PerformedAtUtc,
                    l.PerformedByUserId))
                .ToListAsync(cancellationToken);

            return AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Success(logs);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetPeriodAuditLogs", ex);
            return AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(
        int fiscalYear,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var exists = await _dbContext.AccountingPeriods
                .AsNoTracking()
                .AnyAsync(p => p.FiscalYear == fiscalYear, cancellationToken);

            if (exists)
            {
                return AccountingResult<IReadOnlyList<Guid>>.Conflict("FiscalYearPeriodsExist", nameof(fiscalYear));
            }

            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var createdIds = new List<Guid>(13);
            var (annual, annualLog) = AccountingPeriod.CreateAnnual(Guid.NewGuid(), fiscalYear, timestampUtc, performedByUserId);
            _dbContext.AccountingPeriods.Add(annual);
            _dbContext.AccountingPeriodAuditLogs.Add(annualLog);
            createdIds.Add(annual.Id);

            for (var month = 1; month <= 12; month++)
            {
                var (monthly, monthlyLog) = AccountingPeriod.CreateMonthly(Guid.NewGuid(), fiscalYear, month, annual.Id, timestampUtc, performedByUserId);
                _dbContext.AccountingPeriods.Add(monthly);
                _dbContext.AccountingPeriodAuditLogs.Add(monthlyLog);
                createdIds.Add(monthly.Id);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return AccountingResult<IReadOnlyList<Guid>>.Success(createdIds);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult<IReadOnlyList<Guid>>.Cancelled();
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
            {
                return AccountingResult<IReadOnlyList<Guid>>.Conflict("FiscalYearPeriodsExist", nameof(fiscalYear));
            }

            LogFailure("CreateFiscalYearPeriods", ex);
            return AccountingResult<IReadOnlyList<Guid>>.Failure("AccountingPersistenceFailure");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("CreateFiscalYearPeriods", ex);
            return AccountingResult<IReadOnlyList<Guid>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> ClosePeriodAsync(
        ClosePeriodInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var period = await _dbContext.AccountingPeriods.FirstOrDefaultAsync(p => p.Id == input.PeriodId, cancellationToken);
            if (period is null)
            {
                return AccountingResult.NotFound("PeriodNotFound", nameof(input.PeriodId));
            }

            if (!period.IsAnnual)
            {
                var hasDraftEntries = await _dbContext.JournalEntries
                    .AsNoTracking()
                    .AnyAsync(
                        e => e.AccountingPeriodId == period.Id && e.Status == JournalEntryStatus.Draft,
                        cancellationToken);

                if (hasDraftEntries)
                {
                    return AccountingResult.Conflict(
                        "DraftJournalEntriesExist",
                        nameof(input.PeriodId),
                        "Cannot close a period that contains draft journal entries.");
                }
            }

            var hasOpenMonths = period.IsAnnual
                && await _dbContext.AccountingPeriods
                    .AsNoTracking()
                    .AnyAsync(
                        p => p.ParentAnnualPeriodId == period.Id && p.Status == AccountingPeriodStatus.Open,
                        cancellationToken);

            var auditLog = period.Close(hasOpenMonths, timestampUtc, performedByUserId, input.Notes);
            _dbContext.AccountingPeriodAuditLogs.Add(auditLog);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("PeriodRuleViolation", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure("ClosePeriod", ex);
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("ClosePeriod", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> ReopenPeriodAsync(
        ReopenPeriodInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var period = await _dbContext.AccountingPeriods.FirstOrDefaultAsync(p => p.Id == input.PeriodId, cancellationToken);
            if (period is null)
            {
                return AccountingResult.NotFound("PeriodNotFound", nameof(input.PeriodId));
            }

            var isParentAnnualClosed = false;
            if (!period.IsAnnual && period.ParentAnnualPeriodId.HasValue)
            {
                var parentStatus = await _dbContext.AccountingPeriods
                    .AsNoTracking()
                    .Where(p => p.Id == period.ParentAnnualPeriodId.Value)
                    .Select(p => (AccountingPeriodStatus?)p.Status)
                    .FirstOrDefaultAsync(cancellationToken);

                isParentAnnualClosed = parentStatus != AccountingPeriodStatus.Open;
            }

            var auditLog = period.Reopen(input.Reason, isParentAnnualClosed, timestampUtc, performedByUserId);
            _dbContext.AccountingPeriodAuditLogs.Add(auditLog);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("PeriodRuleViolation", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure("ReopenPeriod", ex);
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("ReopenPeriod", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    // --- Journal Entries ---

    public async Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(
        JournalEntrySearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var query = _dbContext.JournalEntries.AsNoTracking();

            if (criteria.FromDate.HasValue)
            {
                query = query.Where(e => e.EntryDate >= criteria.FromDate.Value);
            }

            if (criteria.ToDate.HasValue)
            {
                query = query.Where(e => e.EntryDate <= criteria.ToDate.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(e => e.Status == criteria.Status.Value);
            }

            if (criteria.EntryType.HasValue)
            {
                query = query.Where(e => e.EntryType == criteria.EntryType.Value);
            }

            if (!string.IsNullOrWhiteSpace(criteria.SourceModule))
            {
                query = query.Where(e => e.SourceModule == criteria.SourceModule);
            }

            if (!string.IsNullOrWhiteSpace(criteria.EntryNumber))
            {
                query = query.Where(e => e.EntryNumber != null && e.EntryNumber.Contains(criteria.EntryNumber));
            }

            if (!string.IsNullOrWhiteSpace(criteria.SourceDocumentNumber))
            {
                query = query.Where(e => e.SourceDocumentNumber != null && e.SourceDocumentNumber.Contains(criteria.SourceDocumentNumber));
            }

            var totalCount = await query.CountAsync(cancellationToken);
            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await query
                .OrderByDescending(e => e.EntryDate)
                .ThenByDescending(e => e.CreatedAtUtc)
                .Skip(skip)
                .Take(criteria.PageSize)
                .Select(e => new JournalEntrySummaryDto(
                    e.Id,
                    e.EntryNumber,
                    e.EntryDate,
                    e.FiscalYear,
                    e.EntryType,
                    e.Status,
                    e.Description,
                    e.TotalDebit,
                    e.TotalCredit,
                    e.Currency,
                    e.SourceModule,
                    e.SourceDocumentType,
                    e.SourceDocumentId,
                    e.SourceDocumentNumber,
                    e.IsReversal,
                    e.ReversalOfJournalEntryId,
                    e.CreatedAtUtc,
                    e.PostedAtUtc))
                .ToListAsync(cancellationToken);

            return AccountingResult<PagedResult<JournalEntrySummaryDto>>.Success(
                new PagedResult<JournalEntrySummaryDto>(items, criteria.PageNumber, criteria.PageSize, totalCount));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<PagedResult<JournalEntrySummaryDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("SearchJournalEntries", ex);
            return AccountingResult<PagedResult<JournalEntrySummaryDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(
        Guid journalEntryId,
        CancellationToken cancellationToken)
    {
        try
        {
            var entry = await _dbContext.JournalEntries
                .AsNoTracking()
                .Include(e => e.Lines)
                .FirstOrDefaultAsync(e => e.Id == journalEntryId, cancellationToken);

            if (entry is null)
            {
                return AccountingResult<JournalEntryDetailsDto>.NotFound("JournalEntryNotFound", nameof(journalEntryId));
            }

            var reversedById = await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.ReversalOfJournalEntryId == entry.Id)
                .Select(e => (Guid?)e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var lines = entry.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new JournalEntryLineDto(
                    l.Id,
                    l.LineNumber,
                    l.AccountId,
                    l.AccountCodeSnapshot,
                    l.AccountNameSnapshot,
                    l.Debit,
                    l.Credit,
                    l.Description,
                    l.CustomerId,
                    l.SupplierId,
                    l.TaxAmount,
                    l.TaxCode))
                .ToList();

            return AccountingResult<JournalEntryDetailsDto>.Success(new JournalEntryDetailsDto(
                entry.Id,
                entry.EntryNumber,
                entry.EntryDate,
                entry.FiscalYear,
                entry.AccountingPeriodId,
                entry.Currency,
                entry.EntryType,
                entry.Status,
                entry.Description,
                entry.Notes,
                entry.TotalDebit,
                entry.TotalCredit,
                entry.SourceModule,
                entry.SourceDocumentType,
                entry.SourceDocumentId,
                entry.SourceDocumentNumber,
                entry.PostingKey,
                entry.ReferenceJournalEntryId,
                entry.DiscountPostingRole,
                entry.IsReversal,
                entry.ReversalOfJournalEntryId,
                reversedById,
                entry.ReversalReason,
                entry.CreatedAtUtc,
                entry.CreatedByUserId,
                entry.PostedAtUtc,
                entry.PostedByUserId,
                entry.CancelledAtUtc,
                entry.CancelledByUserId,
                lines));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<JournalEntryDetailsDto>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetJournalEntry", ex);
            return AccountingResult<JournalEntryDetailsDto>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(
        CreateManualJournalEntryInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var (periodId, periodError) = await _postingEngine.ValidatePostingDateAndGetPeriodAsync(input.EntryDate, cancellationToken);
            if (periodError is not null)
            {
                return MapPostingFailure<Guid>(periodError);
            }

            var journalEntryId = Guid.NewGuid();
            var (lines, lineError) = await BuildDraftLinesAsync(journalEntryId, input.Lines, cancellationToken);
            if (lineError is not null)
            {
                return AccountingResult<Guid>.Conflict(lineError.Code, lineError.Field, lineError.Message);
            }

            var draft = JournalEntry.CreateManualDraft(
                journalEntryId,
                input.EntryDate,
                periodId,
                input.Description,
                timestampUtc,
                performedByUserId,
                lines,
                input.Notes);

            _dbContext.JournalEntries.Add(draft);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return AccountingResult<Guid>.Success(draft.Id);
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult<Guid>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("CreateManualJournalEntryDraft", ex);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> UpdateManualJournalEntryDraftAsync(
        UpdateManualJournalEntryInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var draft = await _dbContext.JournalEntries
                .Include(e => e.Lines)
                .FirstOrDefaultAsync(e => e.Id == input.JournalEntryId, cancellationToken);

            if (draft is null)
            {
                return AccountingResult.NotFound("JournalEntryNotFound", nameof(input.JournalEntryId));
            }

            if (draft.EntryType != JournalEntryType.Manual || draft.Status != JournalEntryStatus.Draft)
            {
                return AccountingResult.Conflict("JournalEntryNotEditableDraft", nameof(input.JournalEntryId));
            }

            var (periodId, periodError) = await _postingEngine.ValidatePostingDateAndGetPeriodAsync(input.EntryDate, cancellationToken);
            if (periodError is not null)
            {
                var mapped = MapPostingFailure<Guid>(periodError);
                return new AccountingResult(mapped.Outcome, mapped.Errors);
            }

            var (lines, lineError) = await BuildDraftLinesAsync(draft.Id, input.Lines, cancellationToken);
            if (lineError is not null)
            {
                return AccountingResult.Conflict(lineError.Code, lineError.Field, lineError.Message);
            }

            draft.UpdateDraft(input.EntryDate, periodId, input.Description, lines, input.Notes);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("JournalEntryNotEditableDraft", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("UpdateManualJournalEntryDraft", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(
        Guid journalEntryId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        // Strictly routed through the centralized AccountingPostingEngine pipeline (no parallel path).
        var result = await _postingEngine.PostManualDraftAsync(journalEntryId, timestampUtc, performedByUserId, cancellationToken);
        return result.Succeeded
            ? AccountingResult<string>.Success(result.EntryNumber!)
            : MapPostingFailure<string>(result);
    }

    public async Task<AccountingResult> CancelManualJournalEntryDraftAsync(
        Guid journalEntryId,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var draft = await _dbContext.JournalEntries.FirstOrDefaultAsync(e => e.Id == journalEntryId, cancellationToken);
            if (draft is null)
            {
                return AccountingResult.NotFound("JournalEntryNotFound", nameof(journalEntryId));
            }

            draft.CancelDraft(timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Cancelled();
        }
        catch (InvalidOperationException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("JournalEntryNotEditableDraft", message: ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("CancelManualJournalEntryDraft", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    // --- Settings & Opening Balances ---

    public async Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _dbContext.AccountingSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

            if (settings is null)
            {
                return AccountingResult<AccountingSettingsDto>.NotFound("AccountingSettingsNotFound");
            }

            return AccountingResult<AccountingSettingsDto>.Success(new AccountingSettingsDto(
                settings.CutoverDate,
                settings.FiscalYearStartMonth,
                settings.Currency,
                settings.UpdatedAtUtc,
                settings.UpdatedByUserId));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountingSettingsDto>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetSettings", ex);
            return AccountingResult<AccountingSettingsDto>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> SetCutoverDateAsync(
        DateOnly cutoverDate,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("SetCutoverDate", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                if (!await AccountingIntegrationSetupWorkflow.AcquireSettingsLockAsync(_dbContext, transaction, cancellationToken))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingResult.Conflict(
                        "CutoverDateLockUnavailable",
                        nameof(cutoverDate),
                        "Could not acquire the exclusive accounting settings lock. Please retry.");
                }

                var settings = await _dbContext.AccountingSettings
                    .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

                if (settings is null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingResult.NotFound("AccountingSettingsNotFound");
                }

                var hasIntegrationJournalEntries = await _dbContext.JournalEntries
                    .AsNoTracking()
                    .AnyAsync(
                        e => e.Status == JournalEntryStatus.Posted
                             && (e.SourceModule == AccountingIntegrationSetupWorkflow.PurchasingModuleKey
                                 || e.SourceModule == AccountingIntegrationSetupWorkflow.SalesModuleKey
                                 || e.SourceModule == AccountingIntegrationSetupWorkflow.InventoryModuleKey),
                        cancellationToken);

                var hasOpeningBalanceRecords = await _dbContext.OpeningBalanceRecords
                    .AsNoTracking()
                    .AnyAsync(cancellationToken);

                var hasNonIntegrationOpeningBalanceJournalEntries = await _dbContext.JournalEntries
                    .AsNoTracking()
                    .AnyAsync(NonIntegrationOpeningBalanceJournalEntryPredicate, cancellationToken);

                if (IsCutoverDateLocked(
                        hasActiveIntegration: false,
                        hasIntegrationJournalEntries,
                        hasOpeningBalanceRecords,
                        hasNonIntegrationOpeningBalanceJournalEntries))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingResult.Conflict(
                        "CutoverDateLocked",
                        nameof(cutoverDate),
                        "Cutover date cannot be changed once opening balances exist or integration journal entries have been posted.");
                }

                settings.SetCutoverDate(cutoverDate, timestampUtc, performedByUserId);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return AccountingResult.Success();
            }
            catch (OperationCanceledException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return AccountingResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return AccountingResult.Conflict("ConcurrencyConflict");
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                LogFailure("SetCutoverDate", ex);
                return AccountingResult.Failure("AccountingPersistenceFailure");
            }
        }
    }

    internal static readonly Expression<Func<JournalEntry, bool>> NonIntegrationOpeningBalanceJournalEntryPredicate =
        e => e.Status == JournalEntryStatus.Posted
             && e.EntryType == JournalEntryType.OpeningBalance
             && (e.SourceModule == null
                 || (e.SourceModule != AccountingIntegrationSetupWorkflow.PurchasingModuleKey
                     && e.SourceModule != AccountingIntegrationSetupWorkflow.SalesModuleKey
                     && e.SourceModule != AccountingIntegrationSetupWorkflow.InventoryModuleKey));

    internal static bool IsCutoverDateLocked(
        bool hasActiveIntegration,
        bool hasIntegrationJournalEntries,
        bool hasOpeningBalanceRecords,
        bool hasNonIntegrationOpeningBalanceJournalEntries) =>
        hasActiveIntegration
        || hasIntegrationJournalEntries
        || hasOpeningBalanceRecords
        || hasNonIntegrationOpeningBalanceJournalEntries;

    public async Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var records = await _dbContext.OpeningBalanceRecords
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking(),
                    r => r.JournalEntryId,
                    e => e.Id,
                    (r, e) => new { Record = r, e.EntryNumber })
                .OrderBy(x => x.Record.CutoverDate)
                .ThenBy(x => x.Record.SubledgerType)
                .Select(x => new OpeningBalanceRecordDto(
                    x.Record.Id,
                    x.Record.SubledgerType,
                    x.Record.ReferenceEntityId,
                    x.Record.CutoverDate,
                    x.Record.JournalEntryId,
                    x.EntryNumber,
                    x.Record.Amount,
                    x.Record.CreatedAtUtc,
                    x.Record.CreatedByUserId))
                .ToListAsync(cancellationToken);

            return AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Success(records);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetOpeningBalanceRecords", ex);
            return AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<Guid>> PostOpeningBalancesAsync(
        PostOpeningBalancesInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        await using var tx = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // Enforce unique opening balance records inside the transaction before posting JE.
            var hasGlLine = input.Lines.Any(l => l.SubledgerType == OpeningBalanceSubledgerType.GeneralLedger);
            if (hasGlLine)
            {
                var glExists = await _dbContext.OpeningBalanceRecords
                    .AsNoTracking()
                    .AnyAsync(
                        r => r.SubledgerType == OpeningBalanceSubledgerType.GeneralLedger
                             && r.ReferenceEntityId == null
                             && r.CutoverDate == input.CutoverDate,
                        cancellationToken);

                if (glExists)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(tx);
                    return AccountingResult<Guid>.Conflict("DuplicateOpeningBalance", nameof(input.CutoverDate), "General Ledger opening balance already exists for this cutover date.");
                }
            }

            foreach (var line in input.Lines.Where(l => l.SubledgerType != OpeningBalanceSubledgerType.GeneralLedger))
            {
                var exists = await _dbContext.OpeningBalanceRecords
                    .AsNoTracking()
                    .AnyAsync(
                        r => r.SubledgerType == line.SubledgerType
                             && r.ReferenceEntityId == line.ReferenceEntityId
                             && r.CutoverDate == input.CutoverDate,
                        cancellationToken);

                if (exists)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(tx);
                    return AccountingResult<Guid>.Conflict(
                        "DuplicateOpeningBalanceSubledgerReference",
                        nameof(input.Lines),
                        $"Opening balance already exists for {line.SubledgerType} '{line.ReferenceEntityId}' on {input.CutoverDate:yyyy-MM-dd}.");
                }
            }

            // Validate that referenced Customer and Supplier entities actually exist before posting.
            var customerIds = input.Lines
                .Where(l => l.SubledgerType == OpeningBalanceSubledgerType.Customer && l.ReferenceEntityId.HasValue)
                .Select(l => l.ReferenceEntityId!.Value)
                .Distinct()
                .ToList();
            if (customerIds.Count > 0)
            {
                var existingCustomerIds = (await _dbContext.Customers
                    .AsNoTracking()
                    .Where(c => customerIds.Contains(c.Id))
                    .Select(c => c.Id)
                    .ToListAsync(cancellationToken))
                    .ToHashSet();

                var missingCustomerId = customerIds.FirstOrDefault(id => !existingCustomerIds.Contains(id));
                if (missingCustomerId != Guid.Empty)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(tx);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingResult<Guid>.NotFound(
                        "CustomerNotFound",
                        nameof(input.Lines),
                        $"Referenced customer '{missingCustomerId}' does not exist.");
                }
            }

            var supplierIds = input.Lines
                .Where(l => l.SubledgerType == OpeningBalanceSubledgerType.Supplier && l.ReferenceEntityId.HasValue)
                .Select(l => l.ReferenceEntityId!.Value)
                .Distinct()
                .ToList();
            if (supplierIds.Count > 0)
            {
                var existingSupplierIds = (await _dbContext.Suppliers
                    .AsNoTracking()
                    .Where(s => supplierIds.Contains(s.Id))
                    .Select(s => s.Id)
                    .ToListAsync(cancellationToken))
                    .ToHashSet();

                var missingSupplierId = supplierIds.FirstOrDefault(id => !existingSupplierIds.Contains(id));
                if (missingSupplierId != Guid.Empty)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(tx);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingResult<Guid>.NotFound(
                        "SupplierNotFound",
                        nameof(input.Lines),
                        $"Referenced supplier '{missingSupplierId}' does not exist.");
                }
            }

            // P5-F02: Restrict Opening Balance journal entries to balance-sheet accounts (Asset, Liability, Equity).
            var accountTypeError = await ValidateOpeningBalanceAccountTypesAsync(input.Lines, cancellationToken);
            if (accountTypeError is not null)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(tx);
                _dbContext.ChangeTracker.Clear();
                return AccountingResult<Guid>.Validation(accountTypeError);
            }

            // Phase 9 (Task 9.1b / DEC-09-01 Option A): Enforce canonical WarehouseId & symmetric Inventory guard.
            var inventoryGuardError = await ValidateAccountingInventoryOpeningBalanceGuardAsync(input, cancellationToken);
            if (inventoryGuardError is not null)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(tx);
                _dbContext.ChangeTracker.Clear();
                return inventoryGuardError;
            }

            var postingLines = input.Lines.Select(l => new JournalPostingLineRequest(
                l.AccountId,
                l.MappingKey,
                l.Debit,
                l.Credit,
                l.Description,
                CustomerId: l.SubledgerType == OpeningBalanceSubledgerType.Customer ? l.ReferenceEntityId : null,
                SupplierId: l.SubledgerType == OpeningBalanceSubledgerType.Supplier ? l.ReferenceEntityId : null)).ToList();

            var postingKey = $"OpeningBalance:{input.CutoverDate:yyyyMMdd}";
            var postingRequest = new JournalPostingRequest(
                input.CutoverDate,
                JournalEntryType.OpeningBalance,
                input.Description,
                SourceModule: "Accounting",
                SourceDocumentType: "OpeningBalance",
                SourceDocumentId: Guid.NewGuid(),
                SourceDocumentNumber: $"OB-{input.CutoverDate:yyyyMMdd}",
                PostingKey: postingKey,
                PostedAtUtc: timestampUtc,
                PerformedByUserId: performedByUserId,
                Lines: postingLines,
                Notes: input.Notes);

            // Strictly delegates to centralized AccountingPostingEngine inside the active transaction.
            var postingResult = await _postingEngine.PostCoreAsync(postingRequest, tx, cancellationToken);
            if (!postingResult.Succeeded)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(tx);
                _dbContext.ChangeTracker.Clear();
                return MapPostingFailure<Guid>(postingResult);
            }

            var postedJournalTotalDebit = _dbContext.JournalEntries.Local
                .FirstOrDefault(e => e.Id == postingResult.JournalEntryId!.Value)?.TotalDebit
                ?? await _dbContext.JournalEntries
                    .AsNoTracking()
                    .Where(e => e.Id == postingResult.JournalEntryId!.Value)
                    .Select(e => e.TotalDebit)
                    .SingleAsync(cancellationToken);

            var summaryAmounts = ComputeOpeningBalanceSummaryAmounts(input.Lines, postedJournalTotalDebit);

            if (hasGlLine)
            {
                _dbContext.OpeningBalanceRecords.Add(OpeningBalanceRecord.Create(
                    Guid.NewGuid(),
                    OpeningBalanceSubledgerType.GeneralLedger,
                    referenceEntityId: null,
                    input.CutoverDate,
                    postingResult.JournalEntryId!.Value,
                    summaryAmounts.GeneralLedgerAmount,
                    timestampUtc,
                    performedByUserId));
            }

            foreach (var subLine in summaryAmounts.SubledgerLines)
            {
                _dbContext.OpeningBalanceRecords.Add(OpeningBalanceRecord.Create(
                    Guid.NewGuid(),
                    subLine.SubledgerType,
                    subLine.ReferenceEntityId,
                    input.CutoverDate,
                    postingResult.JournalEntryId!.Value,
                    subLine.Amount,
                    timestampUtc,
                    performedByUserId));
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return AccountingResult<Guid>.Success(postingResult.JournalEntryId!.Value);
        }
        catch (OperationCanceledException)
        {
            await AccountingPostingEngine.RollbackSafelyAsync(tx);
            _dbContext.ChangeTracker.Clear();
            return AccountingResult<Guid>.Cancelled();
        }
        catch (DbUpdateException ex)
        {
            await AccountingPostingEngine.RollbackSafelyAsync(tx);
            _dbContext.ChangeTracker.Clear();
            if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
            {
                return AccountingResult<Guid>.Conflict("DuplicateOpeningBalance");
            }

            LogFailure("PostOpeningBalances", ex);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            await AccountingPostingEngine.RollbackSafelyAsync(tx);
            _dbContext.ChangeTracker.Clear();
            LogFailure("PostOpeningBalances", ex);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
    }

    // --- Account Mappings ---

    public async Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var items = await _dbContext.AccountMappings
                .AsNoTracking()
                .Join(
                    _dbContext.Accounts.AsNoTracking(),
                    m => m.AccountId,
                    a => a.Id,
                    (m, a) => new { Mapping = m, Account = a })
                .OrderBy(x => x.Mapping.MappingKey)
                .Select(x => new AccountMappingDto(
                    x.Mapping.Id,
                    x.Mapping.MappingKey,
                    x.Mapping.AccountId,
                    x.Account.Code,
                    x.Account.NameEn,
                    x.Account.NameAr,
                    x.Mapping.Description,
                    x.Mapping.IsRequired,
                    x.Mapping.UpdatedAtUtc,
                    x.Mapping.UpdatedByUserId))
                .ToListAsync(cancellationToken);

            return AccountingResult<IReadOnlyList<AccountMappingDto>>.Success(items);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountMappingDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetAccountMappings", ex);
            return AccountingResult<IReadOnlyList<AccountMappingDto>>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult> RemapAccountAsync(
        RemapAccountInput input,
        DateTimeOffset timestampUtc,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            var normalizedKey = input.MappingKey.Trim().ToUpperInvariant();
            var mapping = await _dbContext.AccountMappings
                .FirstOrDefaultAsync(
                    m => EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn) == normalizedKey,
                    cancellationToken);

            if (mapping is null)
            {
                return AccountingResult.NotFound("AccountMappingNotFound", nameof(input.MappingKey));
            }

            var account = await _dbContext.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == input.AccountId, cancellationToken);

            if (account is null || !account.IsActive || !account.IsPostable)
            {
                return AccountingResult.Conflict(
                    "AccountInactiveOrNonPostable",
                    nameof(input.AccountId),
                    "Mapped target account must exist, be active, and be postable.");
            }

            var typeError = ValidateMappingAccountType(normalizedKey, account.AccountType);
            if (typeError is not null)
            {
                return AccountingResult.Conflict(typeError.Code, typeError.Field, typeError.Message);
            }

            mapping.RemapAccount(account.Id, timestampUtc, performedByUserId);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AccountingResult.Success();
        }
        catch (OperationCanceledException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Cancelled();
        }
        catch (DbUpdateConcurrencyException)
        {
            _dbContext.ChangeTracker.Clear();
            return AccountingResult.Conflict("ConcurrencyConflict");
        }
        catch (DbUpdateException ex)
        {
            _dbContext.ChangeTracker.Clear();
            return MapDbUpdateFailure("RemapAccount", ex);
        }
        catch (DbException ex)
        {
            _dbContext.ChangeTracker.Clear();
            LogFailure("RemapAccount", ex);
            return AccountingResult.Failure("AccountingPersistenceFailure");
        }
    }

    // --- GL-Only Reports & Subledger Reconciliation ---

    public async Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(
        AccountLedgerCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var account = await _dbContext.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == criteria.AccountId, cancellationToken);

            if (account is null)
            {
                return AccountingResult<AccountLedgerResult>.NotFound("AccountNotFound", nameof(criteria.AccountId));
            }

            var sign = account.NormalBalance == NormalBalance.Debit ? 1m : -1m;

            var baseQuery = _dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => l.AccountId == criteria.AccountId)
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e => e.Status == JournalEntryStatus.Posted),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { Line = l, Entry = e });

            if (criteria.CustomerId.HasValue)
            {
                baseQuery = baseQuery.Where(x => x.Line.CustomerId == criteria.CustomerId.Value);
            }

            if (criteria.SupplierId.HasValue)
            {
                baseQuery = baseQuery.Where(x => x.Line.SupplierId == criteria.SupplierId.Value);
            }

            var openingRows = await baseQuery
                .Where(x => x.Entry.EntryDate < criteria.FromDate)
                .Select(x => new { x.Line.Debit, x.Line.Credit })
                .ToListAsync(cancellationToken);

            var openingBalance = MoneyValidation.Round2(openingRows.Sum(r => (r.Debit - r.Credit) * sign));

            var periodRows = await baseQuery
                .Where(x => x.Entry.EntryDate >= criteria.FromDate && x.Entry.EntryDate <= criteria.ToDate)
                .OrderBy(x => x.Entry.EntryDate)
                .ThenBy(x => x.Entry.EntryNumber)
                .ThenBy(x => x.Line.LineNumber)
                .Select(x => new
                {
                    x.Entry.Id,
                    x.Entry.EntryNumber,
                    x.Entry.EntryDate,
                    x.Entry.Description,
                    LineDescription = x.Line.Description,
                    x.Entry.SourceModule,
                    x.Entry.SourceDocumentType,
                    x.Entry.SourceDocumentId,
                    x.Entry.SourceDocumentNumber,
                    x.Line.Debit,
                    x.Line.Credit
                })
                .ToListAsync(cancellationToken);

            var running = openingBalance;
            var allLines = new List<AccountLedgerLineDto>(periodRows.Count);
            decimal periodDebit = 0m;
            decimal periodCredit = 0m;

            foreach (var row in periodRows)
            {
                periodDebit += row.Debit;
                periodCredit += row.Credit;
                running = MoneyValidation.Round2(running + (row.Debit - row.Credit) * sign);

                allLines.Add(new AccountLedgerLineDto(
                    row.Id,
                    row.EntryNumber!,
                    row.EntryDate,
                    row.Description,
                    row.LineDescription,
                    row.SourceModule,
                    row.SourceDocumentType,
                    row.SourceDocumentId,
                    row.SourceDocumentNumber,
                    row.Debit,
                    row.Credit,
                    running));
            }

            var skip = (criteria.PageNumber - 1) * criteria.PageSize;
            var pagedLines = allLines.Skip(skip).Take(criteria.PageSize).ToList();
            var hasPostedLines = openingRows.Count > 0 || periodRows.Count > 0;

            return AccountingResult<AccountLedgerResult>.Success(new AccountLedgerResult(
                MapAccount(account, hasPostedLines),
                criteria.FromDate,
                criteria.ToDate,
                openingBalance,
                running,
                MoneyValidation.Round2(periodDebit),
                MoneyValidation.Round2(periodCredit),
                new PagedResult<AccountLedgerLineDto>(pagedLines, criteria.PageNumber, criteria.PageSize, allLines.Count)));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountLedgerResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetAccountLedger", ex);
            return AccountingResult<AccountLedgerResult>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(
        TrialBalanceCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var accounts = await _dbContext.Accounts
                .AsNoTracking()
                .Where(a => a.IsPostable)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);

            var postedLines = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted && e.EntryDate <= criteria.ToDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { l.AccountId, e.EntryDate, l.Debit, l.Credit })
                .ToListAsync(cancellationToken);

            var grouped = postedLines.GroupBy(x => x.AccountId).ToDictionary(g => g.Key, g => g.ToList());
            var resultLines = new List<TrialBalanceLineDto>();

            decimal totalOpenDr = 0m, totalOpenCr = 0m;
            decimal totalPerDr = 0m, totalPerCr = 0m;
            decimal totalCloseDr = 0m, totalCloseCr = 0m;

            foreach (var account in accounts)
            {
                grouped.TryGetValue(account.Id, out var rows);
                rows ??= [];

                var openNet = MoneyValidation.Round2(rows.Where(r => r.EntryDate < criteria.FromDate).Sum(r => r.Debit - r.Credit));
                var perDr = MoneyValidation.Round2(rows.Where(r => r.EntryDate >= criteria.FromDate).Sum(r => r.Debit));
                var perCr = MoneyValidation.Round2(rows.Where(r => r.EntryDate >= criteria.FromDate).Sum(r => r.Credit));
                var closeNet = MoneyValidation.Round2(openNet + perDr - perCr);

                var openDr = openNet > 0m ? openNet : 0m;
                var openCr = openNet < 0m ? -openNet : 0m;
                var closeDr = closeNet > 0m ? closeNet : 0m;
                var closeCr = closeNet < 0m ? -closeNet : 0m;

                if (!criteria.IncludeZeroBalances && openDr == 0m && openCr == 0m && perDr == 0m && perCr == 0m && closeDr == 0m && closeCr == 0m)
                {
                    continue;
                }

                totalOpenDr += openDr;
                totalOpenCr += openCr;
                totalPerDr += perDr;
                totalPerCr += perCr;
                totalCloseDr += closeDr;
                totalCloseCr += closeCr;

                resultLines.Add(new TrialBalanceLineDto(
                    account.Id,
                    account.Code,
                    account.NameEn,
                    account.NameAr,
                    account.AccountType,
                    account.NormalBalance,
                    openDr,
                    openCr,
                    perDr,
                    perCr,
                    closeDr,
                    closeCr));
            }

            totalOpenDr = MoneyValidation.Round2(totalOpenDr);
            totalOpenCr = MoneyValidation.Round2(totalOpenCr);
            totalPerDr = MoneyValidation.Round2(totalPerDr);
            totalPerCr = MoneyValidation.Round2(totalPerCr);
            totalCloseDr = MoneyValidation.Round2(totalCloseDr);
            totalCloseCr = MoneyValidation.Round2(totalCloseCr);

            var isBalanced = totalOpenDr == totalOpenCr && totalPerDr == totalPerCr && totalCloseDr == totalCloseCr;
            var periodWarning = await BuildPeriodWarningAsync(criteria.FromDate, criteria.ToDate, cancellationToken);

            return AccountingResult<TrialBalanceResult>.Success(new TrialBalanceResult(
                criteria.FromDate,
                criteria.ToDate,
                totalOpenDr,
                totalOpenCr,
                totalPerDr,
                totalPerCr,
                totalCloseDr,
                totalCloseCr,
                isBalanced,
                resultLines,
                periodWarning));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<TrialBalanceResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetTrialBalance", ex);
            return AccountingResult<TrialBalanceResult>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(
        PurchaseDiscountReportCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            // GL-only purchase discount report: Recognition minus Reversal strictly on the mapped Purchase Discounts account.
            // Allocation entries are NEVER counted, and the 5110 clearing balance is NEVER used.
            var discountAccountResult = await _postingEngine.ResolveAccountIdAsync(AccountingMappingKeys.PurchaseDiscounts, cancellationToken);
            if (!discountAccountResult.Succeeded)
            {
                return new AccountingResult<PurchaseDiscountReportResult>(discountAccountResult.Outcome, default, discountAccountResult.Errors);
            }

            var discountAccountId = discountAccountResult.Value;

            var rows = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => l.AccountId == discountAccountId)
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e =>
                        e.Status == JournalEntryStatus.Posted
                        && e.EntryDate >= criteria.FromDate
                        && e.EntryDate <= criteria.ToDate
                        && (e.DiscountPostingRole == DiscountPostingRole.Recognition
                            || e.DiscountPostingRole == DiscountPostingRole.Reversal)),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { e.DiscountPostingRole, l.Debit, l.Credit })
                .ToListAsync(cancellationToken);

            var grossRecognized = MoneyValidation.Round2(rows
                .Where(r => r.DiscountPostingRole == DiscountPostingRole.Recognition)
                .Sum(r => r.Credit - r.Debit));

            var reversedOnReturns = MoneyValidation.Round2(rows
                .Where(r => r.DiscountPostingRole == DiscountPostingRole.Reversal)
                .Sum(r => r.Debit - r.Credit));

            var netRecognized = MoneyValidation.Round2(grossRecognized - reversedOnReturns);

            return AccountingResult<PurchaseDiscountReportResult>.Success(
                new PurchaseDiscountReportResult(criteria.FromDate, criteria.ToDate, grossRecognized, reversedOnReturns, netRecognized));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<PurchaseDiscountReportResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetPurchaseDiscountReport", ex);
            return AccountingResult<PurchaseDiscountReportResult>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(
        IncomeStatementCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var (accounts, roles) = await LoadFinancialReportContextAsync(cancellationToken);

            var periodTotalsRaw = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e =>
                        e.Status == JournalEntryStatus.Posted
                        && e.EntryType != JournalEntryType.OpeningBalance
                        && e.EntryDate >= criteria.FromDate
                        && e.EntryDate <= criteria.ToDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { l.AccountId, l.Debit, l.Credit })
                .GroupBy(x => x.AccountId)
                .Select(g => new
                {
                    AccountId = g.Key,
                    TotalDebit = g.Sum(x => x.Debit),
                    TotalCredit = g.Sum(x => x.Credit)
                })
                .ToListAsync(cancellationToken);

            var periodTotals = periodTotalsRaw
                .Select(x => new FinancialReportAccountTotalsInput(x.AccountId, x.TotalDebit, x.TotalCredit))
                .ToList();

            var periodWarning = await BuildPeriodWarningAsync(criteria.FromDate, criteria.ToDate, cancellationToken);

            var result = FinancialReportBuilder.BuildIncomeStatement(
                criteria,
                accounts,
                periodTotals,
                roles,
                periodWarning);

            return AccountingResult<IncomeStatementResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IncomeStatementResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetIncomeStatement", ex);
            return AccountingResult<IncomeStatementResult>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(
        BalanceSheetCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var (accounts, roles) = await LoadFinancialReportContextAsync(cancellationToken);
            var fiscalYearStart = new DateOnly(criteria.AsOfDate.Year, 1, 1);

            var cumulativeTotalsRaw = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e =>
                        e.Status == JournalEntryStatus.Posted
                        && e.EntryDate <= criteria.AsOfDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { l.AccountId, l.Debit, l.Credit })
                .GroupBy(x => x.AccountId)
                .Select(g => new
                {
                    AccountId = g.Key,
                    TotalDebit = g.Sum(x => x.Debit),
                    TotalCredit = g.Sum(x => x.Credit)
                })
                .ToListAsync(cancellationToken);

            var cumulativeTotals = cumulativeTotalsRaw
                .Select(x => new FinancialReportAccountTotalsInput(x.AccountId, x.TotalDebit, x.TotalCredit))
                .ToList();

            var pnlTotalsByBucket = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e =>
                        e.Status == JournalEntryStatus.Posted
                        && e.EntryType != JournalEntryType.OpeningBalance
                        && e.EntryDate <= criteria.AsOfDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new
                    {
                        l.AccountId,
                        IsCurrentYear = e.EntryDate >= fiscalYearStart,
                        l.Debit,
                        l.Credit
                    })
                .Join(
                    _dbContext.Accounts.AsNoTracking().Where(a =>
                        a.AccountType == AccountType.Revenue || a.AccountType == AccountType.Expense),
                    x => x.AccountId,
                    a => a.Id,
                    (x, a) => new { x.IsCurrentYear, a.AccountType, x.Debit, x.Credit })
                .GroupBy(x => new { x.IsCurrentYear, x.AccountType })
                .Select(g => new
                {
                    g.Key.IsCurrentYear,
                    g.Key.AccountType,
                    TotalDebit = g.Sum(x => x.Debit),
                    TotalCredit = g.Sum(x => x.Credit)
                })
                .ToListAsync(cancellationToken);

            var priorYearsEarnings = MoneyValidation.Round2(
                pnlTotalsByBucket
                    .Where(x => !x.IsCurrentYear && x.AccountType == AccountType.Revenue)
                    .Sum(x => x.TotalCredit - x.TotalDebit)
                - pnlTotalsByBucket
                    .Where(x => !x.IsCurrentYear && x.AccountType == AccountType.Expense)
                    .Sum(x => x.TotalDebit - x.TotalCredit));

            var currentYearEarnings = MoneyValidation.Round2(
                pnlTotalsByBucket
                    .Where(x => x.IsCurrentYear && x.AccountType == AccountType.Revenue)
                    .Sum(x => x.TotalCredit - x.TotalDebit)
                - pnlTotalsByBucket
                    .Where(x => x.IsCurrentYear && x.AccountType == AccountType.Expense)
                    .Sum(x => x.TotalDebit - x.TotalCredit));

            var earliestPostedDate = await _dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.Status == JournalEntryStatus.Posted && e.EntryDate <= criteria.AsOfDate)
                .MinAsync(e => (DateOnly?)e.EntryDate, cancellationToken);

            var drillDownFromDate = earliestPostedDate ?? fiscalYearStart;
            if (drillDownFromDate > criteria.AsOfDate)
            {
                drillDownFromDate = fiscalYearStart;
            }

            var periodWarning = await BuildPeriodWarningAsync(drillDownFromDate, criteria.AsOfDate, cancellationToken);

            var result = FinancialReportBuilder.BuildBalanceSheet(
                criteria,
                drillDownFromDate,
                accounts,
                cumulativeTotals,
                priorYearsEarnings,
                currentYearEarnings,
                roles,
                periodWarning);

            return AccountingResult<BalanceSheetResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<BalanceSheetResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetBalanceSheet", ex);
            return AccountingResult<BalanceSheetResult>.Failure("AccountingPersistenceFailure");
        }
    }

    public async Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(
        CashFlowStatementCriteria criteria,
        CancellationToken cancellationToken)
    {
        try
        {
            var (accounts, roles) = await LoadFinancialReportContextAsync(cancellationToken);
            var cashScopeIds = FinancialReportBuilder.ResolveCashScopeAccountIds(accounts, roles).ToList();

            decimal openingCash = 0m;
            decimal closingCash = 0m;

            if (cashScopeIds.Count > 0)
            {
                openingCash = MoneyValidation.Round2(await _dbContext.JournalEntryLines
                    .AsNoTracking()
                    .Where(l => cashScopeIds.Contains(l.AccountId))
                    .Join(
                        _dbContext.JournalEntries.AsNoTracking().Where(e =>
                            e.Status == JournalEntryStatus.Posted
                            && e.EntryDate < criteria.FromDate),
                        l => l.JournalEntryId,
                        e => e.Id,
                        (l, e) => l.Debit - l.Credit)
                    .SumAsync(x => (decimal?)x, cancellationToken) ?? 0m);

                var periodCashDelta = MoneyValidation.Round2(await _dbContext.JournalEntryLines
                    .AsNoTracking()
                    .Where(l => cashScopeIds.Contains(l.AccountId))
                    .Join(
                        _dbContext.JournalEntries.AsNoTracking().Where(e =>
                            e.Status == JournalEntryStatus.Posted
                            && e.EntryDate >= criteria.FromDate
                            && e.EntryDate <= criteria.ToDate),
                        l => l.JournalEntryId,
                        e => e.Id,
                        (l, e) => l.Debit - l.Credit)
                    .SumAsync(x => (decimal?)x, cancellationToken) ?? 0m);

                closingCash = MoneyValidation.Round2(openingCash + periodCashDelta);
            }

            // Minimal per-JE line projection strictly for posted entries inside [FromDate, ToDate]
            // to guarantee exact per-JE cash attribution, internal transfer exclusion,
            // non-cash equity disclosure, and zero balancing plug.
            var periodLinesRaw = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Join(
                    _dbContext.JournalEntries.AsNoTracking().Where(e =>
                        e.Status == JournalEntryStatus.Posted
                        && e.EntryDate >= criteria.FromDate
                        && e.EntryDate <= criteria.ToDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new
                    {
                        JournalEntryId = e.Id,
                        EntryNumber = e.EntryNumber ?? string.Empty,
                        e.EntryDate,
                        e.EntryType,
                        e.Description,
                        l.AccountId,
                        l.Debit,
                        l.Credit
                    })
                .ToListAsync(cancellationToken);

            var periodLines = periodLinesRaw
                .Select(x => new FinancialReportJournalLineInput(
                    x.JournalEntryId,
                    x.EntryNumber,
                    x.EntryDate,
                    x.EntryType,
                    x.Description,
                    x.AccountId,
                    x.Debit,
                    x.Credit))
                .ToList();

            var periodWarning = await BuildPeriodWarningAsync(criteria.FromDate, criteria.ToDate, cancellationToken);

            var result = FinancialReportBuilder.BuildCashFlowStatement(
                criteria,
                accounts,
                roles,
                openingCash,
                closingCash,
                periodLines,
                periodWarning);

            return AccountingResult<CashFlowStatementResult>.Success(result);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<CashFlowStatementResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetCashFlowStatement", ex);
            return AccountingResult<CashFlowStatementResult>.Failure("AccountingPersistenceFailure");
        }
    }

    private async Task<(IReadOnlyList<FinancialReportAccountInput> Accounts, FinancialReportRoleMap Roles)>
        LoadFinancialReportContextAsync(CancellationToken cancellationToken)
    {
        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .OrderBy(a => a.Code)
            .Select(a => new FinancialReportAccountInput(
                a.Id,
                a.Code,
                a.NameEn,
                a.NameAr,
                a.AccountType,
                a.NormalBalance,
                a.IsPostable,
                a.IsActive,
                a.ParentAccountId))
            .ToListAsync(cancellationToken);

        var mappings = await _dbContext.AccountMappings
            .AsNoTracking()
            .Select(m => new { m.MappingKey, m.AccountId })
            .ToListAsync(cancellationToken);

        var mappingDict = mappings
            .GroupBy(m => m.MappingKey.ToUpperInvariant(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().AccountId, StringComparer.Ordinal);

        var accountsById = accounts.ToDictionary(a => a.Id);

        Guid? Resolve(string key) =>
            mappingDict.TryGetValue(key.ToUpperInvariant(), out var id) ? id : null;

        Guid? ResolveSubGroup(params string[] childKeys)
        {
            foreach (var key in childKeys)
            {
                var childId = Resolve(key);
                if (!childId.HasValue || !accountsById.TryGetValue(childId.Value, out var child) || !child.ParentAccountId.HasValue)
                {
                    continue;
                }

                if (accountsById.TryGetValue(child.ParentAccountId.Value, out var parent) && parent.ParentAccountId.HasValue)
                {
                    return parent.Id;
                }
            }

            return null;
        }

        var roles = new FinancialReportRoleMap(
            CashOnHandAccountId: Resolve(AccountingMappingKeys.CashOnHand),
            BankTransferAccountId: Resolve(AccountingMappingKeys.BankTransfer),
            VodafoneCashAccountId: Resolve(AccountingMappingKeys.VodafoneCash),
            AccountsReceivableAccountId: Resolve(AccountingMappingKeys.AccountsReceivable),
            InventoryAccountId: Resolve(AccountingMappingKeys.Inventory),
            SupplierCreditReceivableAccountId: Resolve(AccountingMappingKeys.SupplierCreditReceivable),
            AccountsPayableAccountId: Resolve(AccountingMappingKeys.AccountsPayable),
            CustomerCreditLiabilityAccountId: Resolve(AccountingMappingKeys.CustomerCreditLiability),
            OwnersCapitalAccountId: Resolve(AccountingMappingKeys.OwnersCapital),
            RetainedEarningsAccountId: Resolve(AccountingMappingKeys.RetainedEarnings),
            OpeningBalanceEquityAccountId: Resolve(AccountingMappingKeys.OpeningBalanceEquity),
            SalesRevenueAccountId: Resolve(AccountingMappingKeys.SalesRevenue),
            SalesReturnsAccountId: Resolve(AccountingMappingKeys.SalesReturns),
            SalesDiscountsAccountId: Resolve(AccountingMappingKeys.SalesDiscounts),
            CogsAccountId: Resolve(AccountingMappingKeys.Cogs),
            PurchaseDiscountsAccountId: Resolve(AccountingMappingKeys.PurchaseDiscounts),
            InventoryAdjustmentAccountId: Resolve(AccountingMappingKeys.InventoryAdjustment),
            InventoryShortageAccountId: Resolve(AccountingMappingKeys.InventoryShortage),
            InventorySurplusAccountId: Resolve(AccountingMappingKeys.InventorySurplus),
            CurrentAssetsGroupAccountId: ResolveSubGroup(
                AccountingMappingKeys.Inventory,
                AccountingMappingKeys.AccountsReceivable,
                AccountingMappingKeys.CashOnHand),
            CurrentLiabilitiesGroupAccountId: ResolveSubGroup(
                AccountingMappingKeys.AccountsPayable,
                AccountingMappingKeys.CustomerCreditLiability));

        return (accounts, roles);
    }

    private async Task<FinancialReportPeriodWarningDto> BuildPeriodWarningAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var overlappingMonthly = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .Where(p => p.Month != null && p.StartDate <= toDate && p.EndDate >= fromDate)
            .OrderBy(p => p.FiscalYear)
            .ThenBy(p => p.Month)
            .Select(p => new { p.FiscalYear, p.Month, p.Status, p.ReopenedAtUtc })
            .ToListAsync(cancellationToken);

        var hasOpen = false;
        var hasReopened = false;
        var labels = new List<string>();

        foreach (var period in overlappingMonthly)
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

    public async Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken)
    {
        try
        {
            var keys = new[]
            {
                AccountingMappingKeys.AccountsReceivable,
                AccountingMappingKeys.CustomerCreditLiability,
                AccountingMappingKeys.AccountsPayable,
                AccountingMappingKeys.SupplierCreditReceivable,
                AccountingMappingKeys.Inventory
            };

            var mappings = await _dbContext.AccountMappings
                .AsNoTracking()
                .Where(m => keys.Contains(m.MappingKey))
                .Join(
                    _dbContext.Accounts.AsNoTracking(),
                    m => m.AccountId,
                    a => a.Id,
                    (m, a) => new { m.MappingKey, Account = a })
                .ToDictionaryAsync(x => x.MappingKey, x => x.Account, cancellationToken);

            var accountIds = mappings.Values.Select(a => a.Id).Distinct().ToList();
            var glLines = await _dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => accountIds.Contains(l.AccountId))
                .Join(
                    _dbContext.JournalEntries.AsNoTracking()
                        .Where(e => e.Status == JournalEntryStatus.Posted && e.EntryDate <= asOfDate),
                    l => l.JournalEntryId,
                    e => e.Id,
                    (l, e) => new { l.AccountId, l.Debit, l.Credit })
                .ToListAsync(cancellationToken);

            decimal GetGlBalance(Account account)
            {
                var sign = account.NormalBalance == NormalBalance.Debit ? 1m : -1m;
                return MoneyValidation.Round2(glLines.Where(l => l.AccountId == account.Id).Sum(l => (l.Debit - l.Credit) * sign));
            }

            var settings = await _dbContext.AccountingSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

            var items = new List<SubledgerReconciliationItemDto>();
            var asOfEndExclusiveUtc = new DateTimeOffset(asOfDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

            // Customer Credit Liability (available immediately from Sales CustomerCreditEntries)
            if (mappings.TryGetValue(AccountingMappingKeys.CustomerCreditLiability, out var ccAcc))
            {
                var glBal = GetGlBalance(ccAcc);
                var subEntries = await _dbContext.CustomerCreditEntries
                    .AsNoTracking()
                    .Where(e => e.OccurredAtUtc < asOfEndExclusiveUtc)
                    .Select(e => new { e.Direction, e.Amount })
                    .ToListAsync(cancellationToken);
                var subBal = MoneyValidation.Round2(subEntries.Sum(e => e.Direction == CustomerCreditDirection.Credit ? e.Amount : -e.Amount));
                var variance = MoneyValidation.Round2(glBal - subBal);
                items.Add(new SubledgerReconciliationItemDto(
                    AccountingMappingKeys.CustomerCreditLiability, ccAcc.Code, ccAcc.NameEn, ccAcc.NameAr, glBal, subBal, variance, variance == 0m, true, null));
            }

            // Accounts Receivable (Sales invoices - active payments - return balance reductions - verified exchange offsets per C-02 / UQ-03)
            if (mappings.TryGetValue(AccountingMappingKeys.AccountsReceivable, out var arAcc))
            {
                var glBal = GetGlBalance(arAcc);
                var invTotal = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Status == SalesInvoiceStatus.Approved && i.InvoiceDate <= asOfDate)
                    .SumAsync(i => (decimal?)i.FinalTotal, cancellationToken) ?? 0m;
                var payTotal = await _dbContext.SalesPayments.AsNoTracking()
                    .Where(p => p.Status == SalesPaymentStatus.Active && p.PaymentDate <= asOfDate)
                    .SumAsync(p => (decimal?)p.TotalAmount, cancellationToken) ?? 0m;
                var retTotal = await _dbContext.SalesReturns.AsNoTracking()
                    .Where(r => r.Status == SalesReturnStatus.Approved && r.ReturnDate <= asOfDate)
                    .SumAsync(r => (decimal?)r.BalanceReductionAmount, cancellationToken) ?? 0m;

                var exchangeCandidates = await _dbContext.SalesInvoices.AsNoTracking()
                    .Where(i => i.Status == SalesInvoiceStatus.Approved
                                && i.InvoiceDate <= asOfDate
                                && i.ExchangeForReturnId.HasValue)
                    .Select(i => new { i.Id, ExchangeForReturnId = i.ExchangeForReturnId!.Value, i.FinalTotal })
                    .ToListAsync(cancellationToken);

                var exchangeOffsetTotal = 0m;
                if (exchangeCandidates.Count > 0)
                {
                    var returnIds = exchangeCandidates.Select(i => i.ExchangeForReturnId).Distinct().ToList();
                    var approvedExchangeReturns = await _dbContext.SalesReturns.AsNoTracking()
                        .Where(r => returnIds.Contains(r.Id)
                                    && r.Status == SalesReturnStatus.Approved
                                    && r.ReturnType == SalesReturnType.Exchange
                                    && r.ReturnDate <= asOfDate
                                    && r.ExchangeSalesInvoiceId.HasValue)
                        .Select(r => new { r.Id, ExchangeSalesInvoiceId = r.ExchangeSalesInvoiceId!.Value, r.TotalReturnAmount })
                        .ToListAsync(cancellationToken);

                    exchangeOffsetTotal = ComputeVerifiedExchangeOffsetTotal(
                        exchangeCandidates.Select(i => (i.Id, i.ExchangeForReturnId, i.FinalTotal)).ToList(),
                        approvedExchangeReturns.Select(r => (r.Id, r.ExchangeSalesInvoiceId, r.TotalReturnAmount)).ToList());
                }

                var subBal = MoneyValidation.Round2(invTotal - payTotal - retTotal - exchangeOffsetTotal);
                var variance = MoneyValidation.Round2(glBal - subBal);
                items.Add(new SubledgerReconciliationItemDto(
                    AccountingMappingKeys.AccountsReceivable, arAcc.Code, arAcc.NameEn, arAcc.NameAr, glBal, subBal, variance, variance == 0m, true, null));
            }

            // Accounts Payable (Purchase invoices - active payments - credit settlements - approved returns + return overpayment credits)
            if (mappings.TryGetValue(AccountingMappingKeys.AccountsPayable, out var apAcc))
            {
                var glBal = GetGlBalance(apAcc);
                var invTotal = await _dbContext.PurchaseInvoices.AsNoTracking()
                    .Where(i => i.Status == PurchaseInvoiceStatus.Approved && i.InvoiceDate <= asOfDate)
                    .SumAsync(i => (decimal?)i.FinalTotal, cancellationToken) ?? 0m;
                var payTotal = await _dbContext.SupplierPayments.AsNoTracking()
                    .Where(p => p.Status == SupplierPaymentStatus.Active && p.PaymentDate <= asOfDate)
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                var retTotal = await _dbContext.PurchaseReturns.AsNoTracking()
                    .Where(r => r.Status == PurchaseReturnStatus.Approved && r.ReturnDate <= asOfDate)
                    .SumAsync(r => (decimal?)r.TotalReturnAmount, cancellationToken) ?? 0m;
                var creditSettled = await _dbContext.SupplierCreditEntries.AsNoTracking()
                    .Where(c => c.EntryType == SupplierCreditEntryType.InvoiceSettlement
                                && c.OccurredAtUtc < asOfEndExclusiveUtc)
                    .SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0m;
                var creditIssued = await _dbContext.SupplierCreditEntries.AsNoTracking()
                    .Where(c => c.EntryType == SupplierCreditEntryType.ReturnOverpaymentCredit
                                && c.OccurredAtUtc < asOfEndExclusiveUtc)
                    .SumAsync(c => (decimal?)c.Amount, cancellationToken) ?? 0m;
                var subBal = MoneyValidation.Round2(invTotal - payTotal - creditSettled - retTotal + creditIssued);
                var variance = MoneyValidation.Round2(glBal - subBal);
                items.Add(new SubledgerReconciliationItemDto(
                    AccountingMappingKeys.AccountsPayable, apAcc.Code, apAcc.NameEn, apAcc.NameAr, glBal, subBal, variance, variance == 0m, true, null));
            }

            // Supplier Credits / Advances (Phase 4 SupplierCreditEntries ledger)
            if (mappings.TryGetValue(AccountingMappingKeys.SupplierCreditReceivable, out var scAcc))
            {
                var glBal = GetGlBalance(scAcc);
                var scEntries = await _dbContext.SupplierCreditEntries.AsNoTracking()
                    .Where(e => e.OccurredAtUtc < asOfEndExclusiveUtc)
                    .Select(e => new { e.Direction, e.Amount })
                    .ToListAsync(cancellationToken);
                var subBal = MoneyValidation.Round2(scEntries.Sum(e => e.Direction == SupplierCreditDirection.Credit ? e.Amount : -e.Amount));
                var variance = MoneyValidation.Round2(glBal - subBal);
                items.Add(new SubledgerReconciliationItemDto(
                    AccountingMappingKeys.SupplierCreditReceivable, scAcc.Code, scAcc.NameEn, scAcc.NameAr, glBal, subBal, variance, variance == 0m, true, null));
            }

            // Merchandise Inventory (Phase 7 MWAC RemainingValue subledger, cut off at asOfDate)
            if (mappings.TryGetValue(AccountingMappingKeys.Inventory, out var invAcc))
            {
                var glBal = GetGlBalance(invAcc);
                var hasLaterMovements = await _dbContext.StockMovements.AsNoTracking()
                    .AnyAsync(m => m.OccurredAtUtc >= asOfEndExclusiveUtc, cancellationToken);

                decimal subBal;
                var isAvailable = true;
                string? note = null;

                if (!hasLaterMovements)
                {
                    subBal = MoneyValidation.Round2(
                        await _dbContext.StockBalances.AsNoTracking()
                            .SumAsync(b => (decimal?)b.RemainingValue, cancellationToken) ?? 0m);
                }
                else
                {
                    var hasUncostedMovements = await _dbContext.StockMovements.AsNoTracking()
                        .AnyAsync(m => m.OccurredAtUtc < asOfEndExclusiveUtc && m.TotalCost == null, cancellationToken);

                    if (hasUncostedMovements)
                    {
                        subBal = 0m;
                        isAvailable = false;
                        note = "Historical inventory reconciliation is unavailable because legacy stock movements lack TotalCost snapshots.";
                    }
                    else
                    {
                        var movementTotals = await _dbContext.StockMovements.AsNoTracking()
                            .Where(m => m.OccurredAtUtc < asOfEndExclusiveUtc)
                            .GroupBy(m => m.Direction)
                            .Select(g => new { Direction = g.Key, Total = g.Sum(m => m.TotalCost ?? 0m) })
                            .ToListAsync(cancellationToken);

                        var increases = movementTotals.FirstOrDefault(x => x.Direction == StockMovementDirection.Increase)?.Total ?? 0m;
                        var decreases = movementTotals.FirstOrDefault(x => x.Direction == StockMovementDirection.Decrease)?.Total ?? 0m;
                        subBal = MoneyValidation.Round2(increases - decreases);
                    }
                }

                var variance = isAvailable ? MoneyValidation.Round2(glBal - subBal) : 0m;
                items.Add(new SubledgerReconciliationItemDto(
                    AccountingMappingKeys.Inventory, invAcc.Code, invAcc.NameEn, invAcc.NameAr, glBal, subBal, variance, isAvailable && variance == 0m, isAvailable, note));
            }

            return AccountingResult<SubledgerReconciliationResult>.Success(new SubledgerReconciliationResult(asOfDate, items));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<SubledgerReconciliationResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            LogFailure("GetSubledgerReconciliation", ex);
            return AccountingResult<SubledgerReconciliationResult>.Failure("AccountingPersistenceFailure");
        }
    }

    // --- Helpers ---

    private async Task<AccountingResult<Guid>?> ValidateAccountingInventoryOpeningBalanceGuardAsync(
        PostOpeningBalancesInput input,
        CancellationToken cancellationToken)
    {
        var inventorySubledgerLines = input.Lines
            .Where(l => l.SubledgerType == OpeningBalanceSubledgerType.Inventory)
            .ToList();

        // Standardize OpeningBalanceRecord.ReferenceEntityId for Inventory to WarehouseId.
        if (inventorySubledgerLines.Count > 0)
        {
            var requestedWarehouseIds = inventorySubledgerLines
                .Where(l => l.ReferenceEntityId.HasValue && l.ReferenceEntityId.Value != Guid.Empty)
                .Select(l => l.ReferenceEntityId!.Value)
                .Distinct()
                .ToList();

            var validRequestedWarehouseIds = await _dbContext.Warehouses
                .AsNoTracking()
                .Where(w => requestedWarehouseIds.Contains(w.Id))
                .Select(w => w.Id)
                .ToListAsync(cancellationToken);

            foreach (var line in inventorySubledgerLines)
            {
                if (!line.ReferenceEntityId.HasValue || !validRequestedWarehouseIds.Contains(line.ReferenceEntityId.Value))
                {
                    return AccountingResult<Guid>.Conflict(
                        "InvalidInventoryOpeningBalanceReference",
                        nameof(input.Lines),
                        "For Inventory opening balances, ReferenceEntityId must reference an existing Warehouse ID.");
                }
            }
        }

        var inventoryMappingResult = await _postingEngine.ResolveAccountIdAsync(
            AccountingMappingKeys.Inventory,
            cancellationToken);
        Guid? inventoryAccountId = inventoryMappingResult.Outcome == AccountingOutcome.Succeeded
            ? inventoryMappingResult.Value
            : null;

        var touchesInventory = inventorySubledgerLines.Count > 0
            || input.Lines.Any(l =>
                (!string.IsNullOrWhiteSpace(l.MappingKey)
                 && string.Equals(l.MappingKey.Trim(), AccountingMappingKeys.Inventory, StringComparison.OrdinalIgnoreCase))
                || (inventoryAccountId.HasValue && l.AccountId == inventoryAccountId.Value));

        if (!touchesInventory)
        {
            return null;
        }

        // Single source of truth: Inventory opening balances must be posted through Inventory Opening Balances
        // (which atomically updates both the Inventory Ledger and GL Dr INVENTORY / Cr OPENING_BALANCE_EQUITY).
        return AccountingResult<Guid>.Conflict(
            "InventoryOpeningBalanceOwnedByInventory",
            nameof(input.Lines),
            "Inventory opening balances must be entered from Inventory Opening Balances so the Inventory Ledger and General Ledger stay unified.");
    }

    internal sealed record OpeningBalanceSubledgerSummary(
        OpeningBalanceSubledgerType SubledgerType,
        Guid? ReferenceEntityId,
        decimal Amount);

    internal sealed record OpeningBalanceSummaryAmounts(
        decimal GeneralLedgerAmount,
        IReadOnlyList<OpeningBalanceSubledgerSummary> SubledgerLines);

    /// <summary>
    /// Computes persisted OpeningBalanceRecord summary amounts:
    /// - GeneralLedger summary uses the balanced posted journal's TotalDebit (never summing |Dr|+|Cr|).
    /// - Subledger rows (Customer/Supplier/Inventory) keep their individual single-sided amount.
    /// </summary>
    internal static OpeningBalanceSummaryAmounts ComputeOpeningBalanceSummaryAmounts(
        IReadOnlyList<AccountingOpeningBalanceLineInput> lines,
        decimal postedJournalTotalDebit)
    {
        var subledgerLines = lines
            .Where(l => l.SubledgerType != OpeningBalanceSubledgerType.GeneralLedger)
            .Select(l => new OpeningBalanceSubledgerSummary(
                l.SubledgerType,
                l.ReferenceEntityId,
                MoneyValidation.Round2(l.Debit > 0m ? l.Debit : l.Credit)))
            .ToList();

        return new OpeningBalanceSummaryAmounts(
            MoneyValidation.Round2(postedJournalTotalDebit),
            subledgerLines);
    }

    private async Task<bool> HasPostedLinesAsync(Guid accountId, CancellationToken cancellationToken)
    {
        return await _dbContext.JournalEntryLines
            .AsNoTracking()
            .Where(l => l.AccountId == accountId)
            .Join(
                _dbContext.JournalEntries.AsNoTracking().Where(e => e.Status == JournalEntryStatus.Posted),
                l => l.JournalEntryId,
                e => e.Id,
                (l, e) => l.Id)
            .AnyAsync(cancellationToken);
    }

    private async Task<bool> WouldCreateCycleAsync(Guid accountId, Guid candidateParentId, CancellationToken cancellationToken)
    {
        var currentId = (Guid?)candidateParentId;
        var visited = new HashSet<Guid> { accountId };

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                return true;
            }

            currentId = await _dbContext.Accounts
                .AsNoTracking()
                .Where(a => a.Id == currentId.Value)
                .Select(a => a.ParentAccountId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return false;
    }

    private async Task<(List<JournalEntryLine> Lines, AccountingError? Error)> BuildDraftLinesAsync(
        Guid journalEntryId,
        IReadOnlyList<JournalEntryLineInput> lineInputs,
        CancellationToken cancellationToken)
    {
        var lines = new List<JournalEntryLine>(lineInputs.Count);
        if (lineInputs.Count == 0)
        {
            return (lines, null);
        }

        var accountIds = lineInputs.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, cancellationToken);

        for (var i = 0; i < lineInputs.Count; i++)
        {
            var input = lineInputs[i];
            if (!accounts.TryGetValue(input.AccountId, out var account) || !account.IsActive || !account.IsPostable)
            {
                return ([], new AccountingError("AccountInactiveOrNonPostable", $"Lines[{i}].AccountId"));
            }

            lines.Add(JournalEntryLine.Create(
                journalEntryId,
                lineNumber: i + 1,
                account.Id,
                account.Code,
                account.NameEn,
                input.Debit,
                input.Credit,
                input.Description,
                input.CustomerId,
                input.SupplierId,
                input.TaxAmount,
                input.TaxCode));
        }

        return (lines, null);
    }

    private static AccountDto MapAccount(Account a, bool hasPostedLines) =>
        new(
            a.Id,
            a.Code,
            a.NameEn,
            a.NameAr,
            a.ParentAccountId,
            a.AccountType,
            a.NormalBalance,
            a.IsPostable,
            a.IsSystemAccount,
            a.IsActive,
            a.Description,
            hasPostedLines,
            a.CreatedAtUtc,
            a.CreatedByUserId,
            a.UpdatedAtUtc,
            a.UpdatedByUserId);

    /// <summary>
    /// Computes the sum of verified ExchangeOffsetApplied values across approved Exchange replacement invoices
    /// matching SalesStore.ComputeExchangeOffsetsByInvoiceAsync (C-02).
    /// Only bidirectionally linked pairs (invoice.ExchangeForReturnId == return.Id AND
    /// return.ExchangeSalesInvoiceId == invoice.Id) are counted.
    /// </summary>
    internal static decimal ComputeVerifiedExchangeOffsetTotal(
        IReadOnlyList<(Guid InvoiceId, Guid ExchangeForReturnId, decimal FinalTotal)> exchangeCandidateInvoices,
        IReadOnlyList<(Guid ReturnId, Guid ExchangeSalesInvoiceId, decimal TotalReturnAmount)> approvedExchangeReturns)
    {
        if (exchangeCandidateInvoices.Count == 0 || approvedExchangeReturns.Count == 0)
        {
            return 0m;
        }

        var returnsById = approvedExchangeReturns
            .GroupBy(r => r.ReturnId)
            .ToDictionary(g => g.Key, g => g.First());

        decimal totalOffset = 0m;
        foreach (var inv in exchangeCandidateInvoices)
        {
            if (returnsById.TryGetValue(inv.ExchangeForReturnId, out var salesReturn)
                && salesReturn.ExchangeSalesInvoiceId == inv.InvoiceId)
            {
                totalOffset += Math.Min(salesReturn.TotalReturnAmount, inv.FinalTotal);
            }
        }

        return MoneyValidation.Round2(totalOffset);
    }

    private static AccountingResult<T> MapPostingFailure<T>(PostingResult postingResult)
    {
        if (postingResult.Outcome == PostingOutcome.Cancelled)
        {
            return AccountingResult<T>.Cancelled();
        }

        var errors = (postingResult.Errors ?? [])
            .Select(e => new AccountingError(e.Code, e.Field, e.Message))
            .ToArray();

        return postingResult.Outcome switch
        {
            PostingOutcome.ValidationFailed => AccountingResult<T>.Validation(errors),
            PostingOutcome.NotFound => new AccountingResult<T>(AccountingOutcome.NotFound, default, errors),
            PostingOutcome.PeriodClosed or
            PostingOutcome.BeforeCutoverDate or
            PostingOutcome.DuplicatePosting or
            PostingOutcome.AccountMappingMissing or
            PostingOutcome.AccountInactiveOrNonPostable or
            PostingOutcome.AlreadyReversed or
            PostingOutcome.Conflict => new AccountingResult<T>(AccountingOutcome.Conflict, default, errors),
            _ => new AccountingResult<T>(AccountingOutcome.Failure, default, errors)
        };
    }

    internal static AccountingError? ValidateMappingAccountType(
        string normalizedMappingKey,
        AccountType actualAccountType)
    {
        var expectedType = AccountingSeedProvisioner.GetExpectedAccountTypeForMappingKey(normalizedMappingKey);
        if (expectedType.HasValue && actualAccountType != expectedType.Value)
        {
            return new AccountingError(
                "AccountTypeMismatch",
                nameof(RemapAccountInput.AccountId),
                $"Mapping '{normalizedMappingKey}' requires account type {expectedType.Value}, not {actualAccountType}.");
        }

        return null;
    }

    internal static AccountingError? ValidateOpeningBalanceAccountType(
        int lineIndex,
        AccountType accountType)
    {
        if (!AccountingUseCases.IsBalanceSheetAccountType(accountType))
        {
            return new AccountingError(
                "OpeningBalanceAccountTypeNotAllowed",
                $"Lines[{lineIndex}]",
                $"Opening balance entries may only use Asset, Liability, or Equity accounts (found {accountType}).");
        }

        return null;
    }

    internal static AccountingError? EvaluateDeactivationMappingGuard(bool isSystemAccount, bool isMapped)
    {
        if (!isSystemAccount && isMapped)
        {
            return new AccountingError(
                "AccountMappedCannotDeactivate",
                "accountId",
                "An account currently referenced by an account mapping cannot be deactivated.");
        }

        return null;
    }

    private async Task<AccountingError?> ValidateOpeningBalanceAccountTypesAsync(
        IReadOnlyList<AccountingOpeningBalanceLineInput> lines,
        CancellationToken cancellationToken)
    {
        var accountIds = lines
            .Where(l => l.AccountId.HasValue && l.AccountId.Value != Guid.Empty)
            .Select(l => l.AccountId!.Value)
            .Distinct()
            .ToList();

        var mappingKeys = lines
            .Where(l => !string.IsNullOrWhiteSpace(l.MappingKey))
            .Select(l => l.MappingKey!.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var accountTypesById = accountIds.Count > 0
            ? await _dbContext.Accounts
                .AsNoTracking()
                .Where(a => accountIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.AccountType, cancellationToken)
            : [];

        var mappedAccountIdsByKey = mappingKeys.Count > 0
            ? await _dbContext.AccountMappings
                .AsNoTracking()
                .Where(m => mappingKeys.Contains(EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn)))
                .Select(m => new
                {
                    Key = EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn),
                    m.AccountId
                })
                .ToDictionaryAsync(x => x.Key, x => x.AccountId, StringComparer.Ordinal, cancellationToken)
            : [];

        var missingMappedIds = mappedAccountIdsByKey.Values
            .Where(id => !accountTypesById.ContainsKey(id))
            .Distinct()
            .ToList();

        if (missingMappedIds.Count > 0)
        {
            var extraTypes = await _dbContext.Accounts
                .AsNoTracking()
                .Where(a => missingMappedIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.AccountType, cancellationToken);
            foreach (var kvp in extraTypes)
            {
                accountTypesById[kvp.Key] = kvp.Value;
            }
        }

        var subledgerTypesByAccountId = new Dictionary<Guid, OpeningBalanceSubledgerType>();
        var allResolvedAccountIds = accountTypesById.Keys.ToList();
        if (allResolvedAccountIds.Count > 0)
        {
            var accountMappings = await _dbContext.AccountMappings
                .AsNoTracking()
                .Where(m => allResolvedAccountIds.Contains(m.AccountId))
                .Select(m => new
                {
                    m.AccountId,
                    Key = EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn)
                })
                .ToListAsync(cancellationToken);

            foreach (var mapping in accountMappings)
            {
                var mappedSubledger = AccountingUseCases.ResolveOpeningBalanceSubledgerType(mapping.Key);
                if (mappedSubledger != OpeningBalanceSubledgerType.GeneralLedger)
                {
                    subledgerTypesByAccountId[mapping.AccountId] = mappedSubledger;
                }
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            Guid resolvedId = Guid.Empty;
            if (line.AccountId.HasValue && line.AccountId.Value != Guid.Empty)
            {
                resolvedId = line.AccountId.Value;
            }
            else if (!string.IsNullOrWhiteSpace(line.MappingKey)
                     && mappedAccountIdsByKey.TryGetValue(line.MappingKey.Trim().ToUpperInvariant(), out var mappedId))
            {
                resolvedId = mappedId;
            }

            if (resolvedId != Guid.Empty && accountTypesById.TryGetValue(resolvedId, out var accountType))
            {
                var error = ValidateOpeningBalanceAccountType(i, accountType);
                if (error is not null)
                {
                    return error;
                }

                var expectedSubledgerType = subledgerTypesByAccountId.TryGetValue(resolvedId, out var mappedType)
                    ? mappedType
                    : OpeningBalanceSubledgerType.GeneralLedger;
                if (line.SubledgerType != expectedSubledgerType)
                {
                    return new AccountingError(
                        "OpeningBalanceSubledgerTypeMismatch",
                        $"Lines[{i}].SubledgerType",
                        $"Selected account requires subledger type {expectedSubledgerType}, not {line.SubledgerType}.");
                }
            }
        }

        return null;
    }

    internal AccountingResult MapDbUpdateFailure(string operation, DbUpdateException exception)
    {
        LogFailure(operation, exception);
        return AccountingResult.Failure("AccountingPersistenceFailure");
    }

    private void LogFailure(string operation, Exception exception)
    {
        _logger.LogError("Accounting store operation {Operation} failed with {ExceptionType}.", operation, exception.GetType().FullName);
    }
}
