using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Expenses;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Expenses;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Expenses;

internal sealed class ExpenseStore : IExpenseStore
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IAccountingPostingEngine _postingEngine;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ExpenseStore> _logger;

    public ExpenseStore(
        ApplicationDbContext dbContext,
        IAccountingPostingEngine postingEngine,
        TimeProvider timeProvider,
        ILogger<ExpenseStore> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _postingEngine = postingEngine;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>> GetCategoriesAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureDefaultOperatingExpenseAccountsIfEmptyAsync(cancellationToken);

            var allExpenseAccounts = await _dbContext.Accounts
                .AsNoTracking()
                .Where(a => a.AccountType == AccountType.Expense)
                .OrderBy(a => a.Code)
                .Select(a => new
                {
                    a.Id,
                    a.Code,
                    a.NameEn,
                    a.NameAr,
                    a.ParentAccountId,
                    a.IsPostable,
                    a.IsActive
                })
                .ToListAsync(cancellationToken);

            var operatingRoot = allExpenseAccounts
                .FirstOrDefault(a => string.Equals(a.Code, ExpenseConstants.OperatingExpensesGroupCode, StringComparison.OrdinalIgnoreCase));

            if (operatingRoot is null)
            {
                return ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>.Success([]);
            }

            var descendantIds = GetDescendantIds(
                operatingRoot.Id,
                allExpenseAccounts.Select(a => (a.Id, a.ParentAccountId)));

            var categories = allExpenseAccounts
                .Where(a => descendantIds.Contains(a.Id)
                            && a.IsPostable
                            && (includeInactive || a.IsActive))
                .OrderBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                .Select(a => new ExpenseCategoryOptionDto(a.Id, a.Code, a.NameEn, a.NameAr, a.IsActive))
                .ToList();

            return ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>.Success(categories);
        }
        catch (OperationCanceledException)
        {
            return ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to load operating expense categories.");
            return ExpenseResult<IReadOnlyList<ExpenseCategoryOptionDto>>.Failure(
                ExpenseOutcome.Failure,
                "ExpensePersistenceFailure");
        }
    }

    public async Task<ExpenseResult<ExpenseSearchResult>> SearchAsync(
        ExpenseSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var query = _dbContext.Expenses.AsNoTracking();

            if (criteria.ExpenseAccountId.HasValue)
            {
                query = query.Where(e => e.ExpenseAccountId == criteria.ExpenseAccountId.Value);
            }

            if (criteria.PaymentMethod.HasValue)
            {
                query = query.Where(e => e.PaymentMethod == criteria.PaymentMethod.Value);
            }

            if (criteria.Status.HasValue)
            {
                query = query.Where(e => e.Status == criteria.Status.Value);
            }

            if (criteria.FromDate.HasValue)
            {
                query = query.Where(e => e.ExpenseDate >= criteria.FromDate.Value);
            }

            if (criteria.ToDate.HasValue)
            {
                query = query.Where(e => e.ExpenseDate <= criteria.ToDate.Value);
            }

            if (!string.IsNullOrWhiteSpace(criteria.SearchTerm))
            {
                var term = criteria.SearchTerm.Trim();
                query = query.Where(e =>
                    e.ExpenseNumber.Contains(term)
                    || e.Description.Contains(term)
                    || (e.Payee != null && e.Payee.Contains(term))
                    || (e.ReferenceNumber != null && e.ReferenceNumber.Contains(term)));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var statusTotals = await query
                .GroupBy(e => e.Status)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count(),
                    Total = g.Sum(x => x.Amount)
                })
                .ToListAsync(cancellationToken);

            var postedRow = statusTotals.FirstOrDefault(r => r.Status == ExpenseStatus.Posted);
            var voidedRow = statusTotals.FirstOrDefault(r => r.Status == ExpenseStatus.Voided);
            var totalPostedAmount = MoneyValidation.Round2(postedRow?.Total ?? 0m);
            var postedCount = postedRow?.Count ?? 0;
            var voidedCount = voidedRow?.Count ?? 0;

            // When not explicitly filtering by Status, align the period total with GL Income Statement
            // (original ExpenseDate + void reversal EntryDate per ACC-OQ-04) so cross-month voids reconcile cleanly.
            if (!criteria.Status.HasValue && (criteria.FromDate.HasValue || criteria.ToDate.HasValue))
            {
                var grossTotal = (postedRow?.Total ?? 0m) + (voidedRow?.Total ?? 0m);

                var voidedQuery = _dbContext.Expenses
                    .AsNoTracking()
                    .Where(e => e.Status == ExpenseStatus.Voided);

                if (criteria.ExpenseAccountId.HasValue)
                {
                    voidedQuery = voidedQuery.Where(e => e.ExpenseAccountId == criteria.ExpenseAccountId.Value);
                }

                if (criteria.PaymentMethod.HasValue)
                {
                    voidedQuery = voidedQuery.Where(e => e.PaymentMethod == criteria.PaymentMethod.Value);
                }

                if (!string.IsNullOrWhiteSpace(criteria.SearchTerm))
                {
                    var term = criteria.SearchTerm.Trim();
                    voidedQuery = voidedQuery.Where(e =>
                        e.ExpenseNumber.Contains(term)
                        || e.Description.Contains(term)
                        || (e.Payee != null && e.Payee.Contains(term))
                        || (e.ReferenceNumber != null && e.ReferenceNumber.Contains(term)));
                }

                var voidedCandidates = await voidedQuery
                    .Select(e => new { e.Amount, e.ReversalJournalEntryId, e.VoidedAtUtc })
                    .ToListAsync(cancellationToken);

                var revJeIds = voidedCandidates
                    .Where(e => e.ReversalJournalEntryId.HasValue)
                    .Select(e => e.ReversalJournalEntryId!.Value)
                    .Distinct()
                    .ToList();

                var revDates = revJeIds.Count > 0
                    ? await _dbContext.JournalEntries
                        .AsNoTracking()
                        .Where(je => revJeIds.Contains(je.Id))
                        .ToDictionaryAsync(je => je.Id, je => je.EntryDate, cancellationToken)
                    : new Dictionary<Guid, DateOnly>();

                var reversalsInPeriod = voidedCandidates
                    .Where(e =>
                    {
                        DateOnly? revDate = e.ReversalJournalEntryId.HasValue && revDates.TryGetValue(e.ReversalJournalEntryId.Value, out var d)
                            ? d
                            : (e.VoidedAtUtc.HasValue ? DateOnly.FromDateTime(e.VoidedAtUtc.Value.UtcDateTime) : null);
                        if (!revDate.HasValue)
                        {
                            return false;
                        }
                        if (criteria.FromDate.HasValue && revDate.Value < criteria.FromDate.Value)
                        {
                            return false;
                        }
                        if (criteria.ToDate.HasValue && revDate.Value > criteria.ToDate.Value)
                        {
                            return false;
                        }
                        return true;
                    })
                    .Sum(e => e.Amount);

                totalPostedAmount = MoneyValidation.Round2(grossTotal - reversalsInPeriod);
            }

            var breakdownRaw = await (
                from exp in query.Where(e => e.Status == ExpenseStatus.Posted)
                join acc in _dbContext.Accounts.AsNoTracking() on exp.ExpenseAccountId equals acc.Id
                group exp by new { acc.Id, acc.Code, acc.NameEn, acc.NameAr } into g
                select new ExpenseCategoryBreakdownDto(
                    g.Key.Id,
                    g.Key.Code,
                    g.Key.NameEn,
                    g.Key.NameAr,
                    g.Sum(x => x.Amount),
                    g.Count()))
                .ToListAsync(cancellationToken);

            var breakdown = breakdownRaw
                .Select(b => b with { TotalAmount = MoneyValidation.Round2(b.TotalAmount) })
                .OrderByDescending(b => b.TotalAmount)
                .ThenBy(b => b.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var skip = (criteria.PageNumber - 1) * criteria.PageSize;

            var items = await (
                from exp in query
                join acc in _dbContext.Accounts.AsNoTracking() on exp.ExpenseAccountId equals acc.Id
                join je in _dbContext.JournalEntries.AsNoTracking() on exp.JournalEntryId equals je.Id into jes
                from je in jes.DefaultIfEmpty()
                orderby exp.ExpenseDate descending, exp.CreatedAtUtc descending
                select new ExpenseListItemDto(
                    exp.Id,
                    exp.ExpenseNumber,
                    exp.ExpenseDate,
                    exp.ExpenseAccountId,
                    acc.Code,
                    acc.NameEn,
                    acc.NameAr,
                    exp.Amount,
                    exp.PaymentMethod,
                    exp.Status,
                    exp.Payee,
                    exp.Description,
                    exp.ReferenceNumber,
                    exp.JournalEntryId,
                    je != null ? je.EntryNumber : null,
                    exp.VoidReason,
                    exp.CreatedAtUtc))
                .Skip(skip)
                .Take(criteria.PageSize)
                .ToListAsync(cancellationToken);

            return ExpenseResult<ExpenseSearchResult>.Success(new ExpenseSearchResult(
                items,
                totalCount,
                criteria.PageNumber,
                criteria.PageSize,
                totalPostedAmount,
                postedCount,
                voidedCount,
                breakdown));
        }
        catch (OperationCanceledException)
        {
            return ExpenseResult<ExpenseSearchResult>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to search expenses.");
            return ExpenseResult<ExpenseSearchResult>.Failure(
                ExpenseOutcome.Failure,
                "ExpensePersistenceFailure");
        }
    }

    public async Task<ExpenseResult<ExpenseDetailsDto>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var row = await (
                from exp in _dbContext.Expenses.AsNoTracking()
                where exp.Id == id
                join acc in _dbContext.Accounts.AsNoTracking() on exp.ExpenseAccountId equals acc.Id
                join creator in _dbContext.Users.AsNoTracking() on exp.CreatedByUserId equals creator.Id
                join voider in _dbContext.Users.AsNoTracking() on exp.VoidedByUserId equals voider.Id into voiders
                from voider in voiders.DefaultIfEmpty()
                join je in _dbContext.JournalEntries.AsNoTracking() on exp.JournalEntryId equals je.Id into jes
                from je in jes.DefaultIfEmpty()
                join rev in _dbContext.JournalEntries.AsNoTracking() on exp.ReversalJournalEntryId equals rev.Id into revs
                from rev in revs.DefaultIfEmpty()
                select new ExpenseDetailsDto(
                    exp.Id,
                    exp.ExpenseNumber,
                    exp.ExpenseDate,
                    exp.ExpenseAccountId,
                    acc.Code,
                    acc.NameEn,
                    acc.NameAr,
                    exp.Amount,
                    exp.Currency,
                    exp.PaymentMethod,
                    exp.Status,
                    exp.Payee,
                    exp.Description,
                    exp.ReferenceNumber,
                    exp.Notes,
                    exp.JournalEntryId,
                    je != null ? je.EntryNumber : null,
                    exp.ReversalJournalEntryId,
                    rev != null ? rev.EntryNumber : null,
                    exp.CreatedAtUtc,
                    creator.UserName ?? creator.Email ?? creator.Id,
                    exp.VoidedAtUtc,
                    voider != null ? (voider.UserName ?? voider.Email ?? voider.Id) : null,
                    exp.VoidReason))
                .FirstOrDefaultAsync(cancellationToken);

            if (row is null)
            {
                return ExpenseResult<ExpenseDetailsDto>.Failure(
                    ExpenseOutcome.NotFound,
                    "ExpenseNotFound",
                    nameof(id));
            }

            return ExpenseResult<ExpenseDetailsDto>.Success(row);
        }
        catch (OperationCanceledException)
        {
            return ExpenseResult<ExpenseDetailsDto>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to load expense details for {ExpenseId}.", id);
            return ExpenseResult<ExpenseDetailsDto>.Failure(
                ExpenseOutcome.Failure,
                "ExpensePersistenceFailure");
        }
    }

    public async Task<ExpenseResult<Guid>> CreateAsync(
        CreateExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var timestampUtc = _timeProvider.GetUtcNow();
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return ExpenseResult<Guid>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Could not start transaction for creating expense.");
            return ExpenseResult<Guid>.Failure(ExpenseOutcome.Failure, "ExpensePersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var allExpenseAccounts = await _dbContext.Accounts
                    .AsNoTracking()
                    .Where(a => a.AccountType == AccountType.Expense)
                    .Select(a => new
                    {
                        a.Id,
                        a.Code,
                        a.NameEn,
                        a.NameAr,
                        a.ParentAccountId,
                        a.IsPostable,
                        a.IsActive
                    })
                    .ToListAsync(cancellationToken);

                var operatingRoot = allExpenseAccounts
                    .FirstOrDefault(a => string.Equals(a.Code, ExpenseConstants.OperatingExpensesGroupCode, StringComparison.OrdinalIgnoreCase));

                if (operatingRoot is null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    return ExpenseResult<Guid>.Failure(
                        ExpenseOutcome.AccountInvalid,
                        "OperatingExpensesGroupMissing",
                        nameof(input.ExpenseAccountId));
                }

                var descendantIds = GetDescendantIds(
                    operatingRoot.Id,
                    allExpenseAccounts.Select(a => (a.Id, a.ParentAccountId)));

                var account = allExpenseAccounts.FirstOrDefault(a => a.Id == input.ExpenseAccountId);
                if (account is null || !account.IsActive || !account.IsPostable || !descendantIds.Contains(account.Id))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    return ExpenseResult<Guid>.Failure(
                        ExpenseOutcome.AccountInvalid,
                        "ExpenseAccountInvalid",
                        nameof(input.ExpenseAccountId));
                }

                var expenseId = Guid.NewGuid();
                var expenseNumber = Expense.GenerateExpenseNumber(expenseId, timestampUtc);

                var expense = Expense.Create(
                    expenseId,
                    expenseNumber,
                    input.ExpenseDate,
                    account.Id,
                    input.Amount,
                    input.PaymentMethod,
                    input.Description,
                    timestampUtc,
                    performedByUserId,
                    input.Payee,
                    input.ReferenceNumber,
                    input.Notes);

                _dbContext.Expenses.Add(expense);
                await _dbContext.SaveChangesAsync(cancellationToken);

                var paymentMappingKey = MapPaymentMethodToAccountKey(input.PaymentMethod);
                var headerDescription = Truncate(
                    $"Expense {expense.ExpenseNumber} ({account.NameEn}): {expense.Description}",
                    JournalEntry.DescriptionMaxLength);
                var debitLineDesc = Truncate(
                    $"Expense {expense.ExpenseNumber} - {account.NameEn}",
                    JournalEntryLine.DescriptionMaxLength);
                var creditLineDesc = Truncate(
                    $"Expense {expense.ExpenseNumber} via {input.PaymentMethod}",
                    JournalEntryLine.DescriptionMaxLength);

                var postingResult = await _postingEngine.PostAsync(
                    new JournalPostingRequest(
                        EntryDate: expense.ExpenseDate,
                        EntryType: JournalEntryType.Automatic,
                        Description: headerDescription,
                        SourceModule: ExpenseConstants.SourceModule,
                        SourceDocumentType: ExpenseConstants.SourceDocumentType,
                        SourceDocumentId: expense.Id,
                        SourceDocumentNumber: expense.ExpenseNumber,
                        PostingKey: ExpenseConstants.PostingKey,
                        PostedAtUtc: timestampUtc,
                        PerformedByUserId: performedByUserId,
                        Lines:
                        [
                            new JournalPostingLineRequest(
                                AccountId: account.Id,
                                MappingKey: null,
                                Debit: expense.Amount,
                                Credit: 0m,
                                Description: debitLineDesc),
                            new JournalPostingLineRequest(
                                AccountId: null,
                                MappingKey: paymentMappingKey,
                                Debit: 0m,
                                Credit: expense.Amount,
                                Description: creditLineDesc)
                        ],
                        Notes: expense.Notes),
                    cancellationToken);

                if (!postingResult.Succeeded || !postingResult.JournalEntryId.HasValue)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapPostingFailure<Guid>(postingResult);
                }

                expense.AttachJournalEntry(postingResult.JournalEntryId.Value);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return ExpenseResult<Guid>.Success(expense.Id);
            }
            catch (OperationCanceledException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return ExpenseResult<Guid>.Cancelled();
            }
            catch (DbUpdateException ex)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
                {
                    return ExpenseResult<Guid>.Failure(ExpenseOutcome.Conflict, "DuplicateExpense");
                }

                _logger.LogError(ex, "Failed to save expense.");
                return ExpenseResult<Guid>.Failure(ExpenseOutcome.Failure, "ExpensePersistenceFailure");
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                _logger.LogError(ex, "Failed to create expense.");
                return ExpenseResult<Guid>.Failure(ExpenseOutcome.Failure, "ExpensePersistenceFailure");
            }
        }
    }

    public async Task<ExpenseResult> VoidAsync(
        VoidExpenseInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var timestampUtc = _timeProvider.GetUtcNow();
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return ExpenseResult.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(ex, "Could not start transaction for voiding expense {ExpenseId}.", input.ExpenseId);
            return ExpenseResult.Failure(ExpenseOutcome.Failure, "ExpensePersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                var expense = await _dbContext.Expenses
                    .FirstOrDefaultAsync(e => e.Id == input.ExpenseId, cancellationToken);

                if (expense is null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    return ExpenseResult.Failure(ExpenseOutcome.NotFound, "ExpenseNotFound");
                }

                if (expense.Status == ExpenseStatus.Voided)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    return ExpenseResult.Failure(ExpenseOutcome.Conflict, "ExpenseAlreadyVoided");
                }

                Guid? reversalJournalEntryId = null;
                if (expense.JournalEntryId.HasValue)
                {
                    // Approved ACC-OQ-04: reversal dated on cancellation date in an open accounting period.
                    var reversalDate = DateOnly.FromDateTime(timestampUtc.UtcDateTime);
                    var reversalResult = await _postingEngine.ReverseAsync(
                        new JournalReversalRequest(
                            expense.JournalEntryId.Value,
                            reversalDate,
                            input.Reason,
                            timestampUtc,
                            performedByUserId),
                        cancellationToken);

                    if (!reversalResult.Succeeded || !reversalResult.JournalEntryId.HasValue)
                    {
                        await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return MapPostingFailure(reversalResult);
                    }

                    reversalJournalEntryId = reversalResult.JournalEntryId.Value;
                }

                expense.Void(input.Reason, timestampUtc, performedByUserId, reversalJournalEntryId);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return ExpenseResult.Success();
            }
            catch (OperationCanceledException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return ExpenseResult.Cancelled();
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                _logger.LogError(ex, "Failed to void expense {ExpenseId}.", input.ExpenseId);
                return ExpenseResult.Failure(ExpenseOutcome.Failure, "ExpensePersistenceFailure");
            }
        }
    }

    private async Task EnsureDefaultOperatingExpenseAccountsIfEmptyAsync(CancellationToken cancellationToken)
    {
        var operatingRoot = await _dbContext.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Code == ExpenseConstants.OperatingExpensesGroupCode, cancellationToken);

        if (operatingRoot is null || operatingRoot.AccountType != AccountType.Expense || operatingRoot.IsPostable)
        {
            return;
        }

        var hasChildren = await _dbContext.Accounts
            .AsNoTracking()
            .AnyAsync(a => a.ParentAccountId == operatingRoot.Id, cancellationToken);

        if (hasChildren)
        {
            return;
        }

        var actorId = await ResolveSeedActorUserIdAsync(cancellationToken);
        if (actorId is null)
        {
            return;
        }

        var existingCodes = (await _dbContext.Accounts
                .AsNoTracking()
                .Select(a => a.Code)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var timestampUtc = _timeProvider.GetUtcNow();
        var added = 0;

        foreach (var (code, nameEn, nameAr) in AccountingSeedProvisioner.DefaultOperatingExpenseAccounts)
        {
            if (existingCodes.Contains(code))
            {
                continue;
            }

            var account = Account.Create(
                Guid.NewGuid(),
                code,
                nameEn,
                nameAr,
                AccountType.Expense,
                NormalBalance.Debit,
                isPostable: true,
                isSystemAccount: false,
                timestampUtc,
                actorId,
                operatingRoot.Id,
                operatingRoot.AccountType,
                operatingRoot.IsPostable);

            _dbContext.Accounts.Add(account);
            added++;
        }

        if (added == 0)
        {
            return;
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
        {
            // Another concurrent request seeded the default categories; clear tracked entries and proceed.
            _dbContext.ChangeTracker.Clear();
        }
    }

    private async Task<string?> ResolveSeedActorUserIdAsync(CancellationToken cancellationToken)
    {
        var adminRoleId = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == "ADMIN")
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (adminRoleId is not null)
        {
            var adminId = await _dbContext.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == adminRoleId)
                .Join(
                    _dbContext.Users.AsNoTracking().Where(u => u.IsActive),
                    ur => ur.UserId,
                    u => u.Id,
                    (ur, u) => u.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (adminId is not null)
            {
                return adminId;
            }
        }

        return await _dbContext.Users
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static HashSet<Guid> GetDescendantIds(
        Guid rootId,
        IEnumerable<(Guid Id, Guid? ParentAccountId)> accounts)
    {
        var childrenMap = accounts
            .Where(a => a.ParentAccountId.HasValue)
            .GroupBy(a => a.ParentAccountId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        var result = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(rootId);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!childrenMap.TryGetValue(current, out var children))
            {
                continue;
            }

            foreach (var childId in children)
            {
                if (result.Add(childId))
                {
                    stack.Push(childId);
                }
            }
        }

        return result;
    }

    private static string MapPaymentMethodToAccountKey(ExpensePaymentMethod method) =>
        method switch
        {
            ExpensePaymentMethod.Cash => AccountingMappingKeys.CashOnHand,
            ExpensePaymentMethod.BankTransfer => AccountingMappingKeys.BankTransfer,
            ExpensePaymentMethod.VodafoneCash => AccountingMappingKeys.VodafoneCash,
            _ => throw new ArgumentOutOfRangeException(nameof(method), "Unsupported payment method.")
        };

    private static ExpenseResult<T> MapPostingFailure<T>(PostingResult postingResult)
    {
        var outcome = MapPostingOutcome(postingResult.Outcome);
        var error = postingResult.Errors?.FirstOrDefault();
        return ExpenseResult<T>.Failure(
            outcome,
            error?.Code ?? "AccountingPostingFailed",
            error?.Field,
            error?.Message);
    }

    private static ExpenseResult MapPostingFailure(PostingResult postingResult)
    {
        var outcome = MapPostingOutcome(postingResult.Outcome);
        var error = postingResult.Errors?.FirstOrDefault();
        return ExpenseResult.Failure(
            outcome,
            error?.Code ?? "AccountingPostingFailed",
            error?.Field,
            error?.Message);
    }

    private static ExpenseOutcome MapPostingOutcome(PostingOutcome outcome) =>
        outcome switch
        {
            PostingOutcome.PeriodClosed => ExpenseOutcome.PeriodClosed,
            PostingOutcome.BeforeCutoverDate => ExpenseOutcome.BeforeCutoverDate,
            PostingOutcome.AccountMappingMissing => ExpenseOutcome.AccountMappingMissing,
            PostingOutcome.AccountInactiveOrNonPostable => ExpenseOutcome.AccountInvalid,
            PostingOutcome.DuplicatePosting or PostingOutcome.AlreadyReversed or PostingOutcome.Conflict => ExpenseOutcome.Conflict,
            PostingOutcome.ValidationFailed => ExpenseOutcome.ValidationFailed,
            PostingOutcome.NotFound => ExpenseOutcome.NotFound,
            PostingOutcome.Cancelled => ExpenseOutcome.Cancelled,
            _ => ExpenseOutcome.Failure
        };

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
