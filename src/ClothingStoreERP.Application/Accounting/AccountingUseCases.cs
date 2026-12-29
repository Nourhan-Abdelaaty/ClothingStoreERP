using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Accounting;

public sealed class AccountingUseCases : IAccountingUseCases
{
    private readonly IAccountingStore _store;
    private readonly IAccountingPostingEngine _postingEngine;
    private readonly TimeProvider _timeProvider;

    public AccountingUseCases(
        IAccountingStore store,
        IAccountingPostingEngine postingEngine,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(postingEngine);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _store = store;
        _postingEngine = postingEngine;
        _timeProvider = timeProvider;
    }

    // --- Chart of Accounts ---

    public async Task<AccountingResult<IReadOnlyList<AccountDto>>> GetAccountsAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return EnsureSucceededHasValue(await _store.GetAccountsAsync(includeInactive, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult<AccountDto>> GetAccountAsync(
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (accountId == Guid.Empty)
            {
                return AccountingResult<AccountDto>.NotFound("AccountNotFound", nameof(accountId));
            }

            return EnsureSucceededHasValue(await _store.GetAccountAsync(accountId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountDto>.Cancelled();
        }
    }

    public async Task<AccountingResult<Guid>> CreateAccountAsync(
        CreateAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);
            var code = ValidateRequiredText(input.Code, Account.CodeMaxLength, nameof(input.Code), "AccountCodeRequired", "AccountCodeMaxLength", errors);
            var nameEn = ValidateRequiredText(input.NameEn, Account.NameMaxLength, nameof(input.NameEn), "AccountNameEnRequired", "AccountNameMaxLength", errors);
            var nameAr = ValidateRequiredText(input.NameAr, Account.NameMaxLength, nameof(input.NameAr), "AccountNameArRequired", "AccountNameMaxLength", errors);
            var description = ValidateOptionalText(input.Description, Account.DescriptionMaxLength, nameof(input.Description), "DescriptionMaxLength", errors);

            if (!Enum.IsDefined(input.AccountType))
            {
                errors.Add(new AccountingError("InvalidAccountType", nameof(input.AccountType)));
            }

            if (!Enum.IsDefined(input.NormalBalance))
            {
                errors.Add(new AccountingError("InvalidNormalBalance", nameof(input.NormalBalance)));
            }

            if (input.ParentAccountId.HasValue && input.ParentAccountId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidParentAccountId", nameof(input.ParentAccountId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with
            {
                Code = code,
                NameEn = nameEn,
                NameAr = nameAr,
                Description = description
            };

            return EnsureSucceededHasValue(await _store.CreateAccountAsync(normalized, timestampUtc, userId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<Guid>.Cancelled();
        }
    }

    public async Task<AccountingResult> UpdateAccountDetailsAsync(
        UpdateAccountDetailsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(input.AccountId)));
            }

            var nameEn = ValidateRequiredText(input.NameEn, Account.NameMaxLength, nameof(input.NameEn), "AccountNameEnRequired", "AccountNameMaxLength", errors);
            var nameAr = ValidateRequiredText(input.NameAr, Account.NameMaxLength, nameof(input.NameAr), "AccountNameArRequired", "AccountNameMaxLength", errors);
            var description = ValidateOptionalText(input.Description, Account.DescriptionMaxLength, nameof(input.Description), "DescriptionMaxLength", errors);

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            var normalized = input with { NameEn = nameEn, NameAr = nameAr, Description = description };
            return await _store.UpdateAccountDetailsAsync(normalized, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult> ChangeAccountCodeAsync(
        ChangeAccountCodeInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(input.AccountId)));
            }

            var newCode = ValidateRequiredText(input.NewCode, Account.CodeMaxLength, nameof(input.NewCode), "AccountCodeRequired", "AccountCodeMaxLength", errors);
            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.ChangeAccountCodeAsync(input with { NewCode = newCode }, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult> ReclassifyAccountAsync(
        ReclassifyAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(input.AccountId)));
            }

            if (!Enum.IsDefined(input.NewAccountType))
            {
                errors.Add(new AccountingError("InvalidAccountType", nameof(input.NewAccountType)));
            }

            if (!Enum.IsDefined(input.NewNormalBalance))
            {
                errors.Add(new AccountingError("InvalidNormalBalance", nameof(input.NewNormalBalance)));
            }

            if (input.NewParentAccountId.HasValue)
            {
                if (input.NewParentAccountId.Value == Guid.Empty)
                {
                    errors.Add(new AccountingError("InvalidParentAccountId", nameof(input.NewParentAccountId)));
                }
                else if (input.NewParentAccountId.Value == input.AccountId)
                {
                    errors.Add(new AccountingError("AccountCannotBeOwnParent", nameof(input.NewParentAccountId)));
                }
            }

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.ReclassifyAccountAsync(input, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public Task<AccountingResult> DeactivateAccountAsync(
        Guid accountId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        return SetAccountActiveInternalAsync(accountId, isActive: false, performedByUserId, cancellationToken);
    }

    public Task<AccountingResult> ActivateAccountAsync(
        Guid accountId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        return SetAccountActiveInternalAsync(accountId, isActive: true, performedByUserId, cancellationToken);
    }

    // --- Accounting Periods ---

    public async Task<AccountingResult<IReadOnlyList<AccountingPeriodDto>>> GetPeriodsAsync(
        int? fiscalYear = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (fiscalYear.HasValue && (fiscalYear.Value < AccountingPeriod.MinFiscalYear || fiscalYear.Value > AccountingPeriod.MaxFiscalYear))
            {
                return AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Validation(
                    new AccountingError("InvalidFiscalYear", nameof(fiscalYear)));
            }

            return EnsureSucceededHasValue(await _store.GetPeriodsAsync(fiscalYear, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountingPeriodDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>> GetPeriodAuditLogsAsync(
        Guid periodId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (periodId == Guid.Empty)
            {
                return AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.NotFound("PeriodNotFound", nameof(periodId));
            }

            return EnsureSucceededHasValue(await _store.GetPeriodAuditLogsAsync(periodId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountingPeriodAuditLogDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult<IReadOnlyList<Guid>>> CreateFiscalYearPeriodsAsync(
        CreateFiscalYearPeriodsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.FiscalYear < AccountingPeriod.MinFiscalYear || input.FiscalYear > AccountingPeriod.MaxFiscalYear)
            {
                errors.Add(new AccountingError("InvalidFiscalYear", nameof(input.FiscalYear)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult<IReadOnlyList<Guid>>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.CreateFiscalYearPeriodsAsync(input.FiscalYear, timestampUtc, userId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<Guid>>.Cancelled();
        }
    }

    public async Task<AccountingResult> ClosePeriodAsync(
        ClosePeriodInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.PeriodId == Guid.Empty)
            {
                errors.Add(new AccountingError("PeriodIdRequired", nameof(input.PeriodId)));
            }

            var notes = ValidateOptionalText(input.Notes, AccountingPeriodAuditLog.ReasonMaxLength, nameof(input.Notes), "ReasonMaxLength", errors);
            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.ClosePeriodAsync(input with { Notes = notes }, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult> ReopenPeriodAsync(
        ReopenPeriodInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.PeriodId == Guid.Empty)
            {
                errors.Add(new AccountingError("PeriodIdRequired", nameof(input.PeriodId)));
            }

            var reason = ValidateRequiredText(
                input.Reason,
                AccountingPeriod.ReopenReasonMaxLength,
                nameof(input.Reason),
                "ReopenReasonRequired",
                "ReasonMaxLength",
                errors);

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.ReopenPeriodAsync(input with { Reason = reason }, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    // --- Journal Entries ---

    public async Task<AccountingResult<PagedResult<JournalEntrySummaryDto>>> SearchJournalEntriesAsync(
        JournalEntrySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);
            ValidateOptionalDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (criteria.Status.HasValue && !Enum.IsDefined(criteria.Status.Value))
            {
                errors.Add(new AccountingError("InvalidJournalEntryStatus", nameof(criteria.Status)));
            }

            if (criteria.EntryType.HasValue && !Enum.IsDefined(criteria.EntryType.Value))
            {
                errors.Add(new AccountingError("InvalidJournalEntryType", nameof(criteria.EntryType)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult<PagedResult<JournalEntrySummaryDto>>.Validation(errors.ToArray());
            }

            var normalized = criteria with
            {
                SourceModule = criteria.SourceModule?.Trim(),
                EntryNumber = criteria.EntryNumber?.Trim(),
                SourceDocumentNumber = criteria.SourceDocumentNumber?.Trim()
            };

            return EnsureSucceededHasValue(await _store.SearchJournalEntriesAsync(normalized, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<PagedResult<JournalEntrySummaryDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult<JournalEntryDetailsDto>> GetJournalEntryAsync(
        Guid journalEntryId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (journalEntryId == Guid.Empty)
            {
                return AccountingResult<JournalEntryDetailsDto>.NotFound("JournalEntryNotFound", nameof(journalEntryId));
            }

            return EnsureSucceededHasValue(await _store.GetJournalEntryAsync(journalEntryId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<JournalEntryDetailsDto>.Cancelled();
        }
    }

    public async Task<AccountingResult<Guid>> CreateManualJournalEntryDraftAsync(
        CreateManualJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);
            ValidateEntryDate(input.EntryDate, nameof(input.EntryDate), errors);
            var description = ValidateRequiredText(
                input.Description,
                JournalEntry.DescriptionMaxLength,
                nameof(input.Description),
                "DescriptionRequired",
                "DescriptionMaxLength",
                errors);
            var notes = ValidateOptionalText(input.Notes, JournalEntry.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);
            var lines = ValidateManualLines(input.Lines, requireBalancedForPosting: true, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with { Description = description, Notes = notes, Lines = lines };
            return EnsureSucceededHasValue(await _store.CreateManualJournalEntryDraftAsync(normalized, timestampUtc, userId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<Guid>.Cancelled();
        }
    }

    public async Task<AccountingResult> UpdateManualJournalEntryDraftAsync(
        UpdateManualJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.JournalEntryId == Guid.Empty)
            {
                errors.Add(new AccountingError("JournalEntryIdRequired", nameof(input.JournalEntryId)));
            }

            ValidateEntryDate(input.EntryDate, nameof(input.EntryDate), errors);
            var description = ValidateRequiredText(
                input.Description,
                JournalEntry.DescriptionMaxLength,
                nameof(input.Description),
                "DescriptionRequired",
                "DescriptionMaxLength",
                errors);
            var notes = ValidateOptionalText(input.Notes, JournalEntry.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);
            var lines = ValidateManualLines(input.Lines, requireBalancedForPosting: true, errors);

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            var normalized = input with { Description = description, Notes = notes, Lines = lines };
            return await _store.UpdateManualJournalEntryDraftAsync(normalized, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult<string>> PostManualJournalEntryDraftAsync(
        Guid journalEntryId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (journalEntryId == Guid.Empty)
            {
                errors.Add(new AccountingError("JournalEntryIdRequired", nameof(journalEntryId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult<string>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.PostManualJournalEntryDraftAsync(journalEntryId, timestampUtc, userId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<string>.Cancelled();
        }
    }

    public async Task<AccountingResult> CancelManualJournalEntryDraftAsync(
        Guid journalEntryId,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (journalEntryId == Guid.Empty)
            {
                errors.Add(new AccountingError("JournalEntryIdRequired", nameof(journalEntryId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.CancelManualJournalEntryDraftAsync(journalEntryId, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult<PostingResult>> ReverseJournalEntryAsync(
        ReverseJournalEntryInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (input.OriginalJournalEntryId == Guid.Empty)
            {
                errors.Add(new AccountingError("JournalEntryIdRequired", nameof(input.OriginalJournalEntryId)));
            }

            ValidateEntryDate(input.ReversalDate, nameof(input.ReversalDate), errors);
            var reason = ValidateRequiredText(
                input.ReversalReason,
                JournalEntry.ReversalReasonMaxLength,
                nameof(input.ReversalReason),
                "ReversalReasonRequired",
                "ReversalReasonMaxLength",
                errors);
            var notes = ValidateOptionalText(input.Notes, JournalEntry.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);

            if (errors.Count > 0)
            {
                return AccountingResult<PostingResult>.Validation(errors.ToArray());
            }

            var postingResult = await _postingEngine.ReverseAsync(
                new JournalReversalRequest(
                    input.OriginalJournalEntryId,
                    input.ReversalDate,
                    reason,
                    timestampUtc,
                    userId,
                    notes,
                    AllowSystemEntryReversal: false),
                cancellationToken);

            return MapPostingResult(postingResult);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<PostingResult>.Cancelled();
        }
    }

    // --- Settings & Opening Balances ---

    public async Task<AccountingResult<AccountingSettingsDto>> GetSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return EnsureSucceededHasValue(await _store.GetSettingsAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountingSettingsDto>.Cancelled();
        }
    }

    public async Task<AccountingResult> SetCutoverDateAsync(
        SetCutoverDateInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);
            ValidateEntryDate(input.CutoverDate, nameof(input.CutoverDate), errors);

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.SetCutoverDateAsync(input.CutoverDate, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    public async Task<AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>> GetOpeningBalanceRecordsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return EnsureSucceededHasValue(await _store.GetOpeningBalanceRecordsAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<OpeningBalanceRecordDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult<Guid>> PostOpeningBalancesAsync(
        PostOpeningBalancesInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);
            ValidateEntryDate(input.CutoverDate, nameof(input.CutoverDate), errors);
            var description = ValidateRequiredText(
                input.Description,
                JournalEntry.DescriptionMaxLength,
                nameof(input.Description),
                "DescriptionRequired",
                "DescriptionMaxLength",
                errors);
            var notes = ValidateOptionalText(input.Notes, JournalEntry.NotesMaxLength, nameof(input.Notes), "NotesMaxLength", errors);
            var lines = ValidateOpeningBalanceLines(input.Lines, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<Guid>.Validation(errors.ToArray());
            }

            var normalized = input with { Description = description, Notes = notes, Lines = lines };
            return EnsureSucceededHasValue(await _store.PostOpeningBalancesAsync(normalized, timestampUtc, userId, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<Guid>.Cancelled();
        }
    }

    // --- Account Mappings ---

    public async Task<AccountingResult<IReadOnlyList<AccountMappingDto>>> GetAccountMappingsAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return EnsureSucceededHasValue(await _store.GetAccountMappingsAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IReadOnlyList<AccountMappingDto>>.Cancelled();
        }
    }

    public async Task<AccountingResult> RemapAccountAsync(
        RemapAccountInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);
            var key = ValidateRequiredText(
                input.MappingKey,
                AccountMapping.MappingKeyMaxLength,
                nameof(input.MappingKey),
                "MappingKeyRequired",
                "MappingKeyMaxLength",
                errors);

            if (input.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(input.AccountId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.RemapAccountAsync(
                input with { MappingKey = key.ToUpperInvariant() },
                timestampUtc,
                userId,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    // --- Ledger, Trial Balance & Reports ---

    public async Task<AccountingResult<AccountLedgerResult>> GetAccountLedgerAsync(
        AccountLedgerCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            if (criteria.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(criteria.AccountId)));
            }

            ValidateRequiredDateRange(criteria.FromDate, criteria.ToDate, errors);
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.CustomerId.HasValue && criteria.CustomerId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidCustomerId", nameof(criteria.CustomerId)));
            }

            if (criteria.SupplierId.HasValue && criteria.SupplierId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidSupplierId", nameof(criteria.SupplierId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult<AccountLedgerResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetAccountLedgerAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<AccountLedgerResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<TrialBalanceResult>> GetTrialBalanceAsync(
        TrialBalanceCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidateRequiredDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<TrialBalanceResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetTrialBalanceAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<TrialBalanceResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<PurchaseDiscountReportResult>> GetPurchaseDiscountReportAsync(
        PurchaseDiscountReportCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidateRequiredDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<PurchaseDiscountReportResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetPurchaseDiscountReportAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<PurchaseDiscountReportResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<IncomeStatementResult>> GetIncomeStatementAsync(
        IncomeStatementCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidateRequiredDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<IncomeStatementResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetIncomeStatementAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<IncomeStatementResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<BalanceSheetResult>> GetBalanceSheetAsync(
        BalanceSheetCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidateEntryDate(criteria.AsOfDate, nameof(criteria.AsOfDate), errors);

            if (errors.Count > 0)
            {
                return AccountingResult<BalanceSheetResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetBalanceSheetAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<BalanceSheetResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<CashFlowStatementResult>> GetCashFlowStatementAsync(
        CashFlowStatementCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<AccountingError>();
            ValidateRequiredDateRange(criteria.FromDate, criteria.ToDate, errors);

            if (errors.Count > 0)
            {
                return AccountingResult<CashFlowStatementResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetCashFlowStatementAsync(criteria, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<CashFlowStatementResult>.Cancelled();
        }
    }

    public async Task<AccountingResult<SubledgerReconciliationResult>> GetSubledgerReconciliationAsync(
        DateOnly asOfDate,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<AccountingError>();
            ValidateEntryDate(asOfDate, nameof(asOfDate), errors);

            if (errors.Count > 0)
            {
                return AccountingResult<SubledgerReconciliationResult>.Validation(errors.ToArray());
            }

            return EnsureSucceededHasValue(await _store.GetSubledgerReconciliationAsync(asOfDate, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            return AccountingResult<SubledgerReconciliationResult>.Cancelled();
        }
    }

    // --- Helpers ---

    private async Task<AccountingResult> SetAccountActiveInternalAsync(
        Guid accountId,
        bool isActive,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        var timestampUtc = _timeProvider.GetUtcNow();

        try
        {
            var errors = new List<AccountingError>();
            var userId = ValidateUserId(performedByUserId, errors);

            if (accountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", nameof(accountId)));
            }

            if (errors.Count > 0)
            {
                return AccountingResult.Validation(errors.ToArray());
            }

            return await _store.SetAccountActiveAsync(accountId, isActive, timestampUtc, userId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingResult.Cancelled();
        }
    }

    private static List<JournalEntryLineInput> ValidateManualLines(
        IReadOnlyList<JournalEntryLineInput>? lines,
        bool requireBalancedForPosting,
        List<AccountingError> errors)
    {
        var normalized = new List<JournalEntryLineInput>();
        if (lines is null || lines.Count == 0)
        {
            if (requireBalancedForPosting)
            {
                errors.Add(new AccountingError("AtLeastTwoLinesRequired", nameof(lines)));
            }

            return normalized;
        }

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var fieldPrefix = $"Lines[{i}]";
            if (line is null)
            {
                errors.Add(new AccountingError("LineRequired", fieldPrefix));
                continue;
            }

            if (line.AccountId == Guid.Empty)
            {
                errors.Add(new AccountingError("AccountIdRequired", $"{fieldPrefix}.AccountId"));
            }

            ValidateMoneySide(line.Debit, line.Credit, fieldPrefix, errors);

            if (line.CustomerId.HasValue && line.CustomerId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidCustomerId", $"{fieldPrefix}.CustomerId"));
            }

            if (line.SupplierId.HasValue && line.SupplierId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidSupplierId", $"{fieldPrefix}.SupplierId"));
            }

            if (line.TaxAmount.HasValue && (line.TaxAmount.Value < 0m || !MoneyValidation.HasValidScale(line.TaxAmount.Value)))
            {
                errors.Add(new AccountingError("InvalidTaxAmount", $"{fieldPrefix}.TaxAmount"));
            }

            var taxCode = ValidateOptionalText(line.TaxCode, JournalEntryLine.TaxCodeMaxLength, $"{fieldPrefix}.TaxCode", "TaxCodeMaxLength", errors);
            var desc = ValidateOptionalText(line.Description, JournalEntryLine.DescriptionMaxLength, $"{fieldPrefix}.Description", "LineDescriptionMaxLength", errors);

            totalDebit += line.Debit;
            totalCredit += line.Credit;

            normalized.Add(line with { Description = desc, TaxCode = taxCode });
        }

        if (requireBalancedForPosting)
        {
            if (normalized.Count < 2)
            {
                errors.Add(new AccountingError("AtLeastTwoLinesRequired", nameof(lines)));
            }
            else if (totalDebit <= 0m || totalDebit != totalCredit)
            {
                errors.Add(new AccountingError(
                    "UnbalancedJournalEntry",
                    nameof(lines),
                    $"Total Debit ({MoneyValidation.Round2(totalDebit):F2}) must equal Total Credit ({MoneyValidation.Round2(totalCredit):F2})."));
            }
        }

        return normalized;
    }

    public static bool IsBalanceSheetAccountType(AccountType accountType) =>
        accountType is AccountType.Asset or AccountType.Liability or AccountType.Equity;

    public static OpeningBalanceSubledgerType ResolveOpeningBalanceSubledgerType(string? mappingKey)
    {
        if (string.IsNullOrWhiteSpace(mappingKey))
        {
            return OpeningBalanceSubledgerType.GeneralLedger;
        }

        return mappingKey.Trim().ToUpperInvariant() switch
        {
            AccountingMappingKeys.AccountsReceivable
                => OpeningBalanceSubledgerType.Customer,
            AccountingMappingKeys.CustomerCreditLiability
                => OpeningBalanceSubledgerType.CustomerCredit,
            AccountingMappingKeys.AccountsPayable
                => OpeningBalanceSubledgerType.Supplier,
            AccountingMappingKeys.SupplierCreditReceivable
                => OpeningBalanceSubledgerType.SupplierCredit,
            AccountingMappingKeys.Inventory
                => OpeningBalanceSubledgerType.Inventory,
            _ => OpeningBalanceSubledgerType.GeneralLedger
        };
    }

    private static List<AccountingOpeningBalanceLineInput> ValidateOpeningBalanceLines(
        IReadOnlyList<AccountingOpeningBalanceLineInput>? lines,
        List<AccountingError> errors)
    {
        var normalized = new List<AccountingOpeningBalanceLineInput>();
        if (lines is null || lines.Count < 2)
        {
            errors.Add(new AccountingError("AtLeastTwoLinesRequired", nameof(lines)));
            return normalized;
        }

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;
        var seenSubledgerRefs = new HashSet<(OpeningBalanceSubledgerType SubledgerType, Guid ReferenceEntityId)>();

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var fieldPrefix = $"Lines[{i}]";
            if (line is null)
            {
                errors.Add(new AccountingError("LineRequired", fieldPrefix));
                continue;
            }

            var hasAccountId = line.AccountId.HasValue && line.AccountId.Value != Guid.Empty;
            var hasMappingKey = !string.IsNullOrWhiteSpace(line.MappingKey);
            if (!(hasAccountId ^ hasMappingKey))
            {
                if (hasAccountId && hasMappingKey)
                {
                    errors.Add(new AccountingError("AccountAndMappingMutuallyExclusive", fieldPrefix));
                }
                else
                {
                    errors.Add(new AccountingError("AccountOrMappingRequired", fieldPrefix));
                }
            }

            if (line.AccountId.HasValue && line.AccountId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("InvalidAccountId", $"{fieldPrefix}.AccountId"));
            }

            if (!Enum.IsDefined(line.SubledgerType))
            {
                errors.Add(new AccountingError("InvalidSubledgerType", $"{fieldPrefix}.SubledgerType"));
            }
            else if (line.SubledgerType == OpeningBalanceSubledgerType.GeneralLedger)
            {
                if (line.ReferenceEntityId.HasValue)
                {
                    errors.Add(new AccountingError("GeneralLedgerReferenceNotAllowed", $"{fieldPrefix}.ReferenceEntityId"));
                }
            }
            else if (!line.ReferenceEntityId.HasValue || line.ReferenceEntityId.Value == Guid.Empty)
            {
                errors.Add(new AccountingError("ReferenceEntityIdRequired", $"{fieldPrefix}.ReferenceEntityId"));
            }
            else if (!seenSubledgerRefs.Add((line.SubledgerType, line.ReferenceEntityId.Value)))
            {
                errors.Add(new AccountingError("DuplicateOpeningBalanceSubledgerReference", $"{fieldPrefix}.ReferenceEntityId"));
            }

            ValidateMoneySide(line.Debit, line.Credit, fieldPrefix, errors);

            var desc = ValidateOptionalText(line.Description, JournalEntryLine.DescriptionMaxLength, $"{fieldPrefix}.Description", "LineDescriptionMaxLength", errors);
            var key = hasMappingKey ? line.MappingKey!.Trim().ToUpperInvariant() : null;

            totalDebit += line.Debit;
            totalCredit += line.Credit;

            normalized.Add(line with { MappingKey = key, Description = desc });
        }

        totalDebit = MoneyValidation.Round2(totalDebit);
        totalCredit = MoneyValidation.Round2(totalCredit);

        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            errors.Add(new AccountingError(
                "UnbalancedJournalEntry",
                nameof(lines),
                $"Total Debit ({totalDebit:F2}) must equal Total Credit ({totalCredit:F2})."));
        }

        return normalized;
    }

    private static void ValidateMoneySide(decimal debit, decimal credit, string fieldPrefix, List<AccountingError> errors)
    {
        if (debit < 0m || debit > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(debit))
        {
            errors.Add(new AccountingError("InvalidDebitAmount", $"{fieldPrefix}.Debit"));
        }

        if (credit < 0m || credit > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(credit))
        {
            errors.Add(new AccountingError("InvalidCreditAmount", $"{fieldPrefix}.Credit"));
        }

        if ((debit > 0m) == (credit > 0m))
        {
            errors.Add(new AccountingError("LineMustBeSingleSided", fieldPrefix));
        }
    }

    private static void ValidatePagination(int pageNumber, int pageSize, List<AccountingError> errors)
    {
        if (pageNumber < 1)
        {
            errors.Add(new AccountingError("InvalidPageNumber", nameof(pageNumber)));
        }

        if (pageSize < 1 || pageSize > AccountingDefaults.MaxPageSize)
        {
            errors.Add(new AccountingError("InvalidPageSize", nameof(pageSize)));
        }
    }

    private static void ValidateEntryDate(DateOnly date, string field, List<AccountingError> errors)
    {
        if (date == default || date.Year < AccountingPeriod.MinFiscalYear || date.Year > AccountingPeriod.MaxFiscalYear)
        {
            errors.Add(new AccountingError("InvalidDate", field));
        }
    }

    private static void ValidateOptionalDateRange(DateOnly? fromDate, DateOnly? toDate, List<AccountingError> errors)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            errors.Add(new AccountingError("InvalidDateRange", nameof(fromDate)));
        }
    }

    private static void ValidateRequiredDateRange(DateOnly fromDate, DateOnly toDate, List<AccountingError> errors)
    {
        ValidateEntryDate(fromDate, nameof(fromDate), errors);
        ValidateEntryDate(toDate, nameof(toDate), errors);

        if (fromDate != default && toDate != default && fromDate > toDate)
        {
            errors.Add(new AccountingError("InvalidDateRange", nameof(fromDate)));
        }
    }

    private static string ValidateUserId(string userId, List<AccountingError> errors)
    {
        return ValidateRequiredText(
            userId,
            Account.UserIdMaxLength,
            "performedByUserId",
            "UserIdRequired",
            "UserIdMaxLength",
            errors);
    }

    private static string ValidateRequiredText(
        string? value,
        int maxLength,
        string field,
        string requiredCode,
        string maxLengthCode,
        List<AccountingError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(new AccountingError(requiredCode, field));
            return string.Empty;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors.Add(new AccountingError(maxLengthCode, field));
        }

        return trimmed;
    }

    private static string? ValidateOptionalText(
        string? value,
        int maxLength,
        string field,
        string maxLengthCode,
        List<AccountingError> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors.Add(new AccountingError(maxLengthCode, field));
        }

        return trimmed;
    }

    private static AccountingResult<PostingResult> MapPostingResult(PostingResult postingResult)
    {
        if (postingResult.Succeeded)
        {
            return AccountingResult<PostingResult>.Success(postingResult);
        }

        if (postingResult.Outcome == PostingOutcome.Cancelled)
        {
            return AccountingResult<PostingResult>.Cancelled();
        }

        var errors = (postingResult.Errors ?? [])
            .Select(e => new AccountingError(e.Code, e.Field, e.Message))
            .ToArray();

        return postingResult.Outcome switch
        {
            PostingOutcome.ValidationFailed => AccountingResult<PostingResult>.Validation(errors),
            PostingOutcome.NotFound => new AccountingResult<PostingResult>(AccountingOutcome.NotFound, postingResult, errors),
            PostingOutcome.PeriodClosed or
            PostingOutcome.BeforeCutoverDate or
            PostingOutcome.DuplicatePosting or
            PostingOutcome.AccountMappingMissing or
            PostingOutcome.AccountInactiveOrNonPostable or
            PostingOutcome.AlreadyReversed or
            PostingOutcome.Conflict => new AccountingResult<PostingResult>(AccountingOutcome.Conflict, postingResult, errors),
            _ => new AccountingResult<PostingResult>(AccountingOutcome.Failure, postingResult, errors)
        };
    }

    private static AccountingResult<T> EnsureSucceededHasValue<T>(AccountingResult<T> result)
    {
        if (result.Outcome == AccountingOutcome.Succeeded && result.Value is null)
        {
            return AccountingResult<T>.Failure("AccountingInvalidStoreResult", "Store returned success without a value.");
        }

        return result;
    }
}
