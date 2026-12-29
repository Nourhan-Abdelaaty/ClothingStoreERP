using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Accounting;

internal sealed class AccountingPostingEngine : IAccountingPostingEngine
{
    private const int AppLockTimeoutMs = 30000;
    private const string SequenceLockPrefix = "ClothingStoreERP:Accounting:Sequence:";

    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<AccountingPostingEngine> _logger;

    public AccountingPostingEngine(
        ApplicationDbContext dbContext,
        ILogger<AccountingPostingEngine> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _logger = logger;
    }

    public Task<PostingResult> PostAsync(
        JournalPostingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteInTransactionAsync(
            tx => PostCoreAsync(request, tx, cancellationToken),
            cancellationToken);
    }

    public Task<PostingResult> ReverseAsync(
        JournalReversalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteInTransactionAsync(
            tx => ReverseCoreAsync(request, tx, cancellationToken),
            cancellationToken);
    }

    internal Task<PostingResult> PostManualDraftAsync(
        Guid journalEntryId,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteInTransactionAsync(
            tx => PostManualDraftCoreAsync(journalEntryId, postedAtUtc, performedByUserId, tx, cancellationToken),
            cancellationToken);
    }

    public async Task<AccountingResult<Guid>> ResolveAccountIdAsync(
        string mappingKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mappingKey))
        {
            return AccountingResult<Guid>.Validation(new AccountingError("MappingKeyRequired", nameof(mappingKey)));
        }

        try
        {
            var normalizedKey = mappingKey.Trim().ToUpperInvariant();
            var mapping = await _dbContext.AccountMappings
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    m => EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn) == normalizedKey,
                    cancellationToken);

            if (mapping is null)
            {
                return AccountingResult<Guid>.NotFound("AccountMappingMissing", nameof(mappingKey), $"Account mapping '{normalizedKey}' was not found.");
            }

            var account = await _dbContext.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == mapping.AccountId, cancellationToken);

            if (account is null || !account.IsActive || !account.IsPostable)
            {
                return AccountingResult<Guid>.Conflict(
                    "AccountInactiveOrNonPostable",
                    nameof(mappingKey),
                    $"Mapped account for '{normalizedKey}' is missing, inactive, or non-postable.");
            }

            return AccountingResult<Guid>.Success(account.Id);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<Guid>.Cancelled();
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _logger.LogError("ResolveAccountId failed with {ExceptionType}.", exception.GetType().FullName);
            return AccountingResult<Guid>.Failure("AccountingPersistenceFailure");
        }
    }

    internal async Task<PostingResult> PostCoreAsync(
        JournalPostingRequest request,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        var validationError = ValidatePostingRequest(request);
        if (validationError is not null)
        {
            return validationError;
        }

        // Validate cutover date and open monthly/annual periods at the engine boundary.
        var (periodId, periodError) = await ValidatePostingDateAndGetPeriodAsync(request.EntryDate, cancellationToken);
        if (periodError is not null)
        {
            return periodError;
        }

        // Idempotency check BEFORE sequence allocation so duplicates never leave sequence gaps.
        if (request.SourceDocumentId.HasValue)
        {
            var normalizedModule = request.SourceModule.Trim();
            var normalizedDocType = request.SourceDocumentType.Trim();
            var normalizedPostingKey = request.PostingKey.Trim();

            var duplicateExists = await _dbContext.JournalEntries
                .AsNoTracking()
                .AnyAsync(
                    e => e.Status == JournalEntryStatus.Posted
                         && !e.IsReversal
                         && e.SourceModule == normalizedModule
                         && e.SourceDocumentType == normalizedDocType
                         && e.SourceDocumentId == request.SourceDocumentId.Value
                         && e.PostingKey == normalizedPostingKey,
                    cancellationToken);

            if (duplicateExists)
            {
                return PostingResult.Failure(
                    PostingOutcome.DuplicatePosting,
                    "DuplicatePosting",
                    nameof(request.PostingKey),
                    $"Journal entry already posted for {normalizedModule}/{normalizedDocType}/{request.SourceDocumentId.Value}/{normalizedPostingKey}.");
            }
        }

        // Resolve and verify every line's account (strict XOR already validated above).
        var journalEntryId = Guid.NewGuid();
        var resolvedLines = new List<JournalEntryLine>(request.Lines.Count);
        var mappingCache = new Dictionary<string, Account>(StringComparer.Ordinal);
        var accountCache = new Dictionary<Guid, Account>();

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var lineReq = request.Lines[i];
            Account? account;

            if (!string.IsNullOrWhiteSpace(lineReq.MappingKey))
            {
                var normalizedKey = lineReq.MappingKey.Trim().ToUpperInvariant();
                if (!mappingCache.TryGetValue(normalizedKey, out account))
                {
                    var mapping = await _dbContext.AccountMappings
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            m => EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn) == normalizedKey,
                            cancellationToken);

                    if (mapping is null)
                    {
                        return PostingResult.Failure(
                            PostingOutcome.AccountMappingMissing,
                            "AccountMappingMissing",
                            $"Lines[{i}].MappingKey",
                            $"Account mapping '{normalizedKey}' is not configured.");
                    }

                    account = await _dbContext.Accounts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == mapping.AccountId, cancellationToken);

                    if (account is not null)
                    {
                        mappingCache[normalizedKey] = account;
                    }
                }
            }
            else
            {
                var targetId = lineReq.AccountId!.Value;
                if (!accountCache.TryGetValue(targetId, out account))
                {
                    account = await _dbContext.Accounts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == targetId, cancellationToken);

                    if (account is not null)
                    {
                        accountCache[targetId] = account;
                    }
                }
            }

            if (account is null || !account.IsActive || !account.IsPostable)
            {
                return PostingResult.Failure(
                    PostingOutcome.AccountInactiveOrNonPostable,
                    "AccountInactiveOrNonPostable",
                    $"Lines[{i}]",
                    "Target account does not exist, is inactive, or is not a postable leaf account.");
            }

            resolvedLines.Add(JournalEntryLine.Create(
                journalEntryId,
                lineNumber: i + 1,
                account.Id,
                account.Code,
                account.NameEn,
                lineReq.Debit,
                lineReq.Credit,
                lineReq.Description,
                lineReq.CustomerId,
                lineReq.SupplierId,
                lineReq.TaxAmount,
                lineReq.TaxCode));
        }

        // Concurrency-safe annual sequence allocation inside active transaction.
        var (entryNumber, lockError) = await AllocateNextEntryNumberAsync(
            request.EntryDate.Year,
            request.PostedAtUtc,
            transaction,
            cancellationToken);
        if (lockError is not null)
        {
            return lockError;
        }

        var entry = JournalEntry.CreatePostedAutomatic(
            journalEntryId,
            entryNumber!,
            request.EntryDate,
            periodId,
            request.EntryType,
            request.Description,
            request.SourceModule,
            request.SourceDocumentType,
            request.SourceDocumentId,
            request.SourceDocumentNumber,
            request.PostingKey,
            request.PostedAtUtc,
            request.PerformedByUserId,
            resolvedLines,
            request.ReferenceJournalEntryId,
            request.DiscountPostingRole,
            request.Notes);

        _dbContext.JournalEntries.Add(entry);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return PostingResult.Success(entry.Id, entry.EntryNumber!);
    }

    internal async Task<PostingResult> ReverseCoreAsync(
        JournalReversalRequest request,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (request.OriginalJournalEntryId == Guid.Empty)
        {
            return PostingResult.Validation(new PostingError("JournalEntryIdRequired", nameof(request.OriginalJournalEntryId)));
        }

        if (request.ReversalDate == default
            || request.ReversalDate.Year < AccountingPeriod.MinFiscalYear
            || request.ReversalDate.Year > AccountingPeriod.MaxFiscalYear)
        {
            return PostingResult.Validation(new PostingError("InvalidDate", nameof(request.ReversalDate)));
        }

        if (string.IsNullOrWhiteSpace(request.ReversalReason))
        {
            return PostingResult.Validation(new PostingError("ReversalReasonRequired", nameof(request.ReversalReason)));
        }

        if (string.IsNullOrWhiteSpace(request.PerformedByUserId))
        {
            return PostingResult.Validation(new PostingError("UserIdRequired", nameof(request.PerformedByUserId)));
        }

        var (periodId, periodError) = await ValidatePostingDateAndGetPeriodAsync(request.ReversalDate, cancellationToken);
        if (periodError is not null)
        {
            return periodError;
        }

        var original = await _dbContext.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.Id == request.OriginalJournalEntryId, cancellationToken);

        if (original is null)
        {
            return PostingResult.Failure(PostingOutcome.NotFound, "JournalEntryNotFound", nameof(request.OriginalJournalEntryId));
        }

        if (original.Status != JournalEntryStatus.Posted)
        {
            return PostingResult.Failure(PostingOutcome.ValidationFailed, "OnlyPostedEntryCanBeReversed", nameof(request.OriginalJournalEntryId));
        }

        if (!request.AllowSystemEntryReversal && original.EntryType != JournalEntryType.Manual)
        {
            return PostingResult.Failure(
                PostingOutcome.ValidationFailed,
                "OnlyManualEntryCanBeReversed",
                nameof(request.OriginalJournalEntryId),
                "Only manual posted journal entries can be reversed directly. Reverse automatic or opening balance entries from their source module.");
        }

        if (original.IsReversal)
        {
            return PostingResult.Failure(PostingOutcome.ValidationFailed, "CannotReverseReversalEntry", nameof(request.OriginalJournalEntryId));
        }

        if (request.ReversalDate < original.EntryDate)
        {
            return PostingResult.Failure(
                PostingOutcome.ValidationFailed,
                "ReversalDateBeforeOriginalEntryDate",
                nameof(request.ReversalDate),
                $"Reversal date {request.ReversalDate:yyyy-MM-dd} cannot be earlier than the original entry date {original.EntryDate:yyyy-MM-dd}.");
        }

        var alreadyReversed = await _dbContext.JournalEntries
            .AsNoTracking()
            .AnyAsync(e => e.ReversalOfJournalEntryId == original.Id, cancellationToken);

        if (alreadyReversed)
        {
            return PostingResult.Failure(PostingOutcome.AlreadyReversed, "JournalEntryAlreadyReversed", nameof(request.OriginalJournalEntryId));
        }

        var (entryNumber, lockError) = await AllocateNextEntryNumberAsync(
            request.ReversalDate.Year,
            request.PostedAtUtc,
            transaction,
            cancellationToken);
        if (lockError is not null)
        {
            return lockError;
        }

        var reversal = JournalEntry.CreatePostedReversal(
            Guid.NewGuid(),
            original,
            entryNumber!,
            request.ReversalDate,
            periodId,
            request.ReversalReason,
            request.PostedAtUtc,
            request.PerformedByUserId,
            request.Notes);

        _dbContext.JournalEntries.Add(reversal);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return PostingResult.Success(reversal.Id, reversal.EntryNumber!);
    }

    internal sealed record ClosingLineSpec(
        Guid AccountId,
        string AccountCode,
        string AccountName,
        decimal Debit,
        decimal Credit,
        string Description);

    internal async Task<PostingResult> PostClosingEntryCoreAsync(
        DateOnly closingDate,
        Guid closingPeriodId,
        string description,
        Guid sourceDocumentId,
        string sourceDocumentNumber,
        string postingKey,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        IReadOnlyList<ClosingLineSpec> lineSpecs,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (lineSpecs.Count < 2)
        {
            return PostingResult.Validation(new PostingError("AtLeastTwoLinesRequired", nameof(lineSpecs)));
        }

        var totalDebit = MoneyValidation.Round2(lineSpecs.Sum(l => l.Debit));
        var totalCredit = MoneyValidation.Round2(lineSpecs.Sum(l => l.Credit));
        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            return PostingResult.Validation(new PostingError("UnbalancedJournalEntry", nameof(lineSpecs)));
        }

        var (entryNumber, lockError) = await AllocateNextEntryNumberAsync(
            closingDate.Year,
            postedAtUtc,
            transaction,
            cancellationToken);
        if (lockError is not null)
        {
            return lockError;
        }

        var entryId = Guid.NewGuid();
        var lines = lineSpecs
            .Select((spec, index) => JournalEntryLine.Create(
                entryId,
                index + 1,
                spec.AccountId,
                spec.AccountCode,
                spec.AccountName,
                spec.Debit,
                spec.Credit,
                spec.Description))
            .ToList();

        var entry = JournalEntry.CreatePostedAutomatic(
            entryId,
            entryNumber!,
            closingDate,
            closingPeriodId,
            JournalEntryType.Closing,
            description,
            sourceModule: "Accounting",
            sourceDocumentType: FiscalYearClosingDocumentType,
            sourceDocumentId: sourceDocumentId,
            sourceDocumentNumber: sourceDocumentNumber,
            postingKey: postingKey,
            postedAtUtc: postedAtUtc,
            postedByUserId: performedByUserId,
            lines: lines);

        _dbContext.JournalEntries.Add(entry);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return PostingResult.Success(entry.Id, entry.EntryNumber!);
    }

    internal async Task<PostingResult> ReverseClosingEntryCoreAsync(
        Guid closingJournalEntryId,
        DateOnly reversalDate,
        string reason,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        var original = await _dbContext.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.Id == closingJournalEntryId, cancellationToken);

        if (original is null)
        {
            return PostingResult.Failure(PostingOutcome.NotFound, "JournalEntryNotFound", nameof(closingJournalEntryId));
        }

        if (original.EntryType != JournalEntryType.Closing || original.Status != JournalEntryStatus.Posted || original.IsReversal)
        {
            return PostingResult.Failure(PostingOutcome.ValidationFailed, "OnlyClosingEntryCanBeReversedHere", nameof(closingJournalEntryId));
        }

        var alreadyReversed = await _dbContext.JournalEntries
            .AsNoTracking()
            .AnyAsync(e => e.ReversalOfJournalEntryId == original.Id, cancellationToken);

        if (alreadyReversed)
        {
            return PostingResult.Failure(PostingOutcome.AlreadyReversed, "JournalEntryAlreadyReversed", nameof(closingJournalEntryId));
        }

        var (entryNumber, lockError) = await AllocateNextEntryNumberAsync(
            reversalDate.Year,
            postedAtUtc,
            transaction,
            cancellationToken);
        if (lockError is not null)
        {
            return lockError;
        }

        var reversal = JournalEntry.CreatePostedReversal(
            Guid.NewGuid(),
            original,
            entryNumber!,
            reversalDate,
            original.AccountingPeriodId,
            reason,
            postedAtUtc,
            performedByUserId);

        _dbContext.JournalEntries.Add(reversal);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return PostingResult.Success(reversal.Id, reversal.EntryNumber!);
    }

    internal const string FiscalYearClosingDocumentType = "FiscalYearClosing";

    private async Task<PostingResult> PostManualDraftCoreAsync(
        Guid journalEntryId,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (journalEntryId == Guid.Empty)
        {
            return PostingResult.Validation(new PostingError("JournalEntryIdRequired", nameof(journalEntryId)));
        }

        var draft = await _dbContext.JournalEntries
            .Include(e => e.Lines)
            .FirstOrDefaultAsync(e => e.Id == journalEntryId, cancellationToken);

        if (draft is null)
        {
            return PostingResult.Failure(PostingOutcome.NotFound, "JournalEntryNotFound", nameof(journalEntryId));
        }

        if (draft.EntryType != JournalEntryType.Manual || draft.Status != JournalEntryStatus.Draft)
        {
            return PostingResult.Failure(PostingOutcome.Conflict, "JournalEntryNotEditableDraft", nameof(journalEntryId));
        }

        var (_, periodError) = await ValidatePostingDateAndGetPeriodAsync(draft.EntryDate, cancellationToken);
        if (periodError is not null)
        {
            return periodError;
        }

        if (draft.Lines.Count < 2 || draft.TotalDebit <= 0m || draft.TotalDebit != draft.TotalCredit)
        {
            return PostingResult.Validation(new PostingError(
                "UnbalancedJournalEntry",
                "Lines",
                "Manual journal entry must contain at least two lines with positive equal debit and credit totals."));
        }

        var accountIds = draft.Lines.Select(l => l.AccountId).Distinct().ToList();
        var activePostableCount = await _dbContext.Accounts
            .AsNoTracking()
            .CountAsync(a => accountIds.Contains(a.Id) && a.IsActive && a.IsPostable, cancellationToken);

        if (activePostableCount != accountIds.Count)
        {
            return PostingResult.Failure(
                PostingOutcome.AccountInactiveOrNonPostable,
                "AccountInactiveOrNonPostable",
                "Lines",
                "One or more accounts on this draft entry are missing, inactive, or non-postable.");
        }

        var (entryNumber, lockError) = await AllocateNextEntryNumberAsync(
            draft.EntryDate.Year,
            postedAtUtc,
            transaction,
            cancellationToken);
        if (lockError is not null)
        {
            return lockError;
        }

        draft.Post(entryNumber!, postedAtUtc, performedByUserId);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return PostingResult.Success(draft.Id, draft.EntryNumber!);
    }

    internal async Task<(Guid PeriodId, PostingResult? Error)> ValidatePostingDateAndGetPeriodAsync(
        DateOnly entryDate,
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.AccountingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

        if (settings is null || !settings.CutoverDate.HasValue)
        {
            return (Guid.Empty, PostingResult.Failure(
                PostingOutcome.BeforeCutoverDate,
                "CutoverDateNotConfigured",
                nameof(entryDate),
                "Accounting cutover date must be configured before posting journal entries."));
        }

        if (entryDate < settings.CutoverDate.Value)
        {
            return (Guid.Empty, PostingResult.Failure(
                PostingOutcome.BeforeCutoverDate,
                "BeforeCutoverDate",
                nameof(entryDate),
                $"Posting date {entryDate:yyyy-MM-dd} is before the accounting cutover date {settings.CutoverDate.Value:yyyy-MM-dd}."));
        }

        var monthlyPeriod = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.FiscalYear == entryDate.Year && p.Month == entryDate.Month,
                cancellationToken);

        if (monthlyPeriod is null)
        {
            return (Guid.Empty, PostingResult.Failure(
                PostingOutcome.PeriodClosed,
                "PeriodNotFound",
                nameof(entryDate),
                $"No accounting period exists for {entryDate.Year}-{entryDate.Month:D2}."));
        }

        if (!monthlyPeriod.IsOpen)
        {
            return (Guid.Empty, PostingResult.Failure(
                PostingOutcome.PeriodClosed,
                "PeriodClosed",
                nameof(entryDate),
                $"Accounting period {entryDate.Year}-{entryDate.Month:D2} is closed."));
        }

        var annualPeriod = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == monthlyPeriod.ParentAnnualPeriodId,
                cancellationToken);

        if (annualPeriod is null || !annualPeriod.IsOpen)
        {
            return (Guid.Empty, PostingResult.Failure(
                PostingOutcome.PeriodClosed,
                "AnnualPeriodClosed",
                nameof(entryDate),
                $"Annual accounting period {entryDate.Year} is closed or missing."));
        }

        return (monthlyPeriod.Id, null);
    }

    private async Task<(string? EntryNumber, PostingResult? Error)> AllocateNextEntryNumberAsync(
        int fiscalYear,
        DateTimeOffset timestampUtc,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        var lockError = await AcquireSequenceLockAsync(fiscalYear, transaction, cancellationToken);
        if (lockError is not null)
        {
            return (null, lockError);
        }

        var sequence = await _dbContext.JournalNumberSequences
            .FirstOrDefaultAsync(s => s.FiscalYear == fiscalYear, cancellationToken);

        if (sequence is null)
        {
            sequence = JournalNumberSequence.Create(fiscalYear, timestampUtc);
            _dbContext.JournalNumberSequences.Add(sequence);
        }

        var entryNumber = sequence.AllocateNext(timestampUtc);
        return (entryNumber, null);
    }

    private async Task<PostingResult?> AcquireSequenceLockAsync(
        int fiscalYear,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return PostingResult.Failure(PostingOutcome.Failure, "SequenceLockFailed", message: "SQL Server transaction is required for journal sequence locking.");
        }

        await using var command = sqlConnection.CreateCommand();
        command.Transaction = sqlTransaction;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @lockTimeout;
            SELECT @result;
            """;
        command.Parameters.Add(new SqlParameter("@resource", $"{SequenceLockPrefix}{fiscalYear}"));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        if (rawResult is int returnCode && returnCode >= 0)
        {
            return null;
        }

        return PostingResult.Failure(
            PostingOutcome.Conflict,
            "SequenceLockTimeout",
            message: $"Could not acquire journal number sequence lock for fiscal year {fiscalYear}.");
    }

    private async Task<PostingResult> ExecuteInTransactionAsync(
        Func<IDbContextTransaction, Task<PostingResult>> action,
        CancellationToken cancellationToken)
    {
        var ambientTransaction = _dbContext.Database.CurrentTransaction;
        var ownsTransaction = ambientTransaction is null;
        IDbContextTransaction? transaction = ambientTransaction;

        try
        {
            if (ownsTransaction)
            {
                transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            }

            var result = await action(transaction!);

            if (ownsTransaction)
            {
                if (result.Succeeded)
                {
                    await transaction!.CommitAsync(cancellationToken);
                }
                else
                {
                    await RollbackSafelyAsync(transaction!);
                    _dbContext.ChangeTracker.Clear();
                }
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            if (ownsTransaction && transaction is not null)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
            }

            return PostingResult.Cancelled();
        }
        catch (DbUpdateException exception)
        {
            if (ownsTransaction && transaction is not null)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
            }

            if (FindSqlException(exception) is { Number: 2601 or 2627 })
            {
                return PostingResult.Failure(
                    PostingOutcome.DuplicatePosting,
                    "DuplicatePosting",
                    message: "A conflicting or duplicate journal entry already exists.");
            }

            _logger.LogError("Accounting posting failed with {ExceptionType}.", exception.GetType().FullName);
            return PostingResult.Failure(PostingOutcome.Failure, "AccountingPersistenceFailure");
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            if (ownsTransaction && transaction is not null)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
            }

            _logger.LogError("Accounting posting failed with {ExceptionType}.", exception.GetType().FullName);
            return PostingResult.Failure(PostingOutcome.Failure, "AccountingPersistenceFailure");
        }
        finally
        {
            if (ownsTransaction && transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    internal static PostingResult? ValidatePostingRequest(JournalPostingRequest request)
    {
        var errors = new List<PostingError>();

        if (request.EntryDate == default
            || request.EntryDate.Year < AccountingPeriod.MinFiscalYear
            || request.EntryDate.Year > AccountingPeriod.MaxFiscalYear)
        {
            errors.Add(new PostingError("InvalidDate", nameof(request.EntryDate)));
        }

        if (request.EntryType is not (JournalEntryType.Automatic or JournalEntryType.OpeningBalance))
        {
            errors.Add(new PostingError("InvalidEntryType", nameof(request.EntryType)));
        }

        if (request.EntryType == JournalEntryType.Automatic
            && (!request.SourceDocumentId.HasValue || request.SourceDocumentId.Value == Guid.Empty))
        {
            errors.Add(new PostingError(
                "SourceDocumentIdRequired",
                nameof(request.SourceDocumentId),
                "Automatic postings require a non-empty SourceDocumentId for idempotency."));
        }

        if (string.IsNullOrWhiteSpace(request.Description))
        {
            errors.Add(new PostingError("DescriptionRequired", nameof(request.Description)));
        }

        if (string.IsNullOrWhiteSpace(request.SourceModule))
        {
            errors.Add(new PostingError("SourceModuleRequired", nameof(request.SourceModule)));
        }

        if (string.IsNullOrWhiteSpace(request.SourceDocumentType))
        {
            errors.Add(new PostingError("SourceDocumentTypeRequired", nameof(request.SourceDocumentType)));
        }

        if (string.IsNullOrWhiteSpace(request.PostingKey))
        {
            errors.Add(new PostingError("PostingKeyRequired", nameof(request.PostingKey)));
        }

        if (string.IsNullOrWhiteSpace(request.PerformedByUserId))
        {
            errors.Add(new PostingError("UserIdRequired", nameof(request.PerformedByUserId)));
        }

        if (request.Lines is null || request.Lines.Count < 2)
        {
            errors.Add(new PostingError("AtLeastTwoLinesRequired", nameof(request.Lines)));
            return PostingResult.Validation(errors.ToArray());
        }

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = request.Lines[i];
            var prefix = $"Lines[{i}]";

            if (line is null)
            {
                errors.Add(new PostingError("LineRequired", prefix));
                continue;
            }

            var hasAccountId = line.AccountId.HasValue && line.AccountId.Value != Guid.Empty;
            var hasMappingKey = !string.IsNullOrWhiteSpace(line.MappingKey);

            // Strict XOR: exactly one of AccountId or MappingKey must be supplied.
            if (!(hasAccountId ^ hasMappingKey))
            {
                errors.Add(new PostingError(
                    hasAccountId && hasMappingKey
                        ? "AccountAndMappingMutuallyExclusive"
                        : "AccountOrMappingRequired",
                    prefix));
            }

            if (line.AccountId.HasValue && line.AccountId.Value == Guid.Empty)
            {
                errors.Add(new PostingError("InvalidAccountId", $"{prefix}.AccountId"));
            }

            if (line.Debit < 0m || line.Debit > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(line.Debit))
            {
                errors.Add(new PostingError("InvalidDebitAmount", $"{prefix}.Debit"));
            }

            if (line.Credit < 0m || line.Credit > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(line.Credit))
            {
                errors.Add(new PostingError("InvalidCreditAmount", $"{prefix}.Credit"));
            }

            if ((line.Debit > 0m) == (line.Credit > 0m))
            {
                errors.Add(new PostingError("LineMustBeSingleSided", prefix));
            }

            totalDebit += line.Debit;
            totalCredit += line.Credit;
        }

        totalDebit = MoneyValidation.Round2(totalDebit);
        totalCredit = MoneyValidation.Round2(totalCredit);

        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            errors.Add(new PostingError(
                "UnbalancedJournalEntry",
                nameof(request.Lines),
                $"Total Debit ({totalDebit:F2}) must equal Total Credit ({totalCredit:F2})."));
        }

        return errors.Count > 0 ? PostingResult.Validation(errors.ToArray()) : null;
    }

    internal static SqlException? FindSqlException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is SqlException sqlException)
            {
                return sqlException;
            }
        }

        return null;
    }

    internal static async Task RollbackSafelyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
        catch (DbException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}
