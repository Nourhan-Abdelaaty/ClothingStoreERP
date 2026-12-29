using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Accounting;

public sealed class JournalEntry
{
    public const string DefaultCurrency = "EGP";
    public const string EntryNumberPrefix = "JE";

    public const int EntryNumberMaxLength = 30;
    public const int CurrencyMaxLength = 3;
    public const int DescriptionMaxLength = 500;
    public const int NotesMaxLength = 1000;
    public const int SourceModuleMaxLength = 50;
    public const int SourceDocumentTypeMaxLength = 50;
    public const int SourceDocumentNumberMaxLength = 100;
    public const int PostingKeyMaxLength = 50;
    public const int ReversalReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private readonly List<JournalEntryLine> _lines = [];

    private JournalEntry()
    {
        Currency = DefaultCurrency;
        Description = null!;
        CreatedByUserId = null!;
    }

    private JournalEntry(
        Guid id,
        string? entryNumber,
        DateOnly entryDate,
        int fiscalYear,
        Guid accountingPeriodId,
        JournalEntryType entryType,
        JournalEntryStatus status,
        string description,
        string? notes,
        decimal totalDebit,
        decimal totalCredit,
        string? sourceModule,
        string? sourceDocumentType,
        Guid? sourceDocumentId,
        string? sourceDocumentNumber,
        string? postingKey,
        Guid? referenceJournalEntryId,
        DiscountPostingRole discountPostingRole,
        bool isReversal,
        Guid? reversalOfJournalEntryId,
        string? reversalReason,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        DateTimeOffset? postedAtUtc,
        string? postedByUserId,
        IEnumerable<JournalEntryLine> lines)
    {
        Id = id;
        EntryNumber = entryNumber;
        EntryDate = entryDate;
        FiscalYear = fiscalYear;
        AccountingPeriodId = accountingPeriodId;
        Currency = DefaultCurrency;
        EntryType = entryType;
        Status = status;
        Description = description;
        Notes = notes;
        TotalDebit = totalDebit;
        TotalCredit = totalCredit;
        SourceModule = sourceModule;
        SourceDocumentType = sourceDocumentType;
        SourceDocumentId = sourceDocumentId;
        SourceDocumentNumber = sourceDocumentNumber;
        PostingKey = postingKey;
        ReferenceJournalEntryId = referenceJournalEntryId;
        DiscountPostingRole = discountPostingRole;
        IsReversal = isReversal;
        ReversalOfJournalEntryId = reversalOfJournalEntryId;
        ReversalReason = reversalReason;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        PostedAtUtc = postedAtUtc;
        PostedByUserId = postedByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// Null while Draft or Cancelled; assigned annual sequential JE-YYYY-NNNNNN on posting.
    /// </summary>
    public string? EntryNumber { get; private set; }

    public DateOnly EntryDate { get; private set; }

    public int FiscalYear { get; private set; }

    public Guid AccountingPeriodId { get; private set; }

    public string Currency { get; private set; }

    public JournalEntryType EntryType { get; private set; }

    public JournalEntryStatus Status { get; private set; }

    public string Description { get; private set; }

    public string? Notes { get; private set; }

    public decimal TotalDebit { get; private set; }

    public decimal TotalCredit { get; private set; }

    public string? SourceModule { get; private set; }

    public string? SourceDocumentType { get; private set; }

    public Guid? SourceDocumentId { get; private set; }

    public string? SourceDocumentNumber { get; private set; }

    public string? PostingKey { get; private set; }

    /// <summary>
    /// Links DiscountAllocation / ReturnApproval / ReturnDiscountAllocationReversal entries
    /// to their original Recognition or Allocation journal entry.
    /// </summary>
    public Guid? ReferenceJournalEntryId { get; private set; }

    public DiscountPostingRole DiscountPostingRole { get; private set; }

    public bool IsReversal { get; private set; }

    public Guid? ReversalOfJournalEntryId { get; private set; }

    public string? ReversalReason { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public string? PostedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<JournalEntryLine> Lines => _lines.AsReadOnly();

    public bool IsBalanced => TotalDebit > 0m && TotalDebit == TotalCredit;

    public static string FormatEntryNumber(int fiscalYear, int sequenceNumber)
    {
        if (fiscalYear < AccountingPeriod.MinFiscalYear || fiscalYear > AccountingPeriod.MaxFiscalYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fiscalYear),
                $"Fiscal year must be between {AccountingPeriod.MinFiscalYear} and {AccountingPeriod.MaxFiscalYear}.");
        }

        if (sequenceNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber), "Sequence number must be at least 1.");
        }

        var formatted = $"{EntryNumberPrefix}-{fiscalYear:D4}-{sequenceNumber:D6}";
        if (formatted.Length > EntryNumberMaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(sequenceNumber), "Formatted entry number exceeds maximum length.");
        }

        return formatted;
    }

    public static JournalEntry CreateManualDraft(
        Guid id,
        DateOnly entryDate,
        Guid accountingPeriodId,
        string description,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<JournalEntryLine> lines,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(id));
        }

        ValidateEntryDateAndPeriod(entryDate, accountingPeriodId);
        var normalizedDescription = ValidateRequiredText(description, DescriptionMaxLength, nameof(description));
        var normalizedNotes = NormalizeOptionalText(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = ValidateRequiredText(createdByUserId, UserIdMaxLength, nameof(createdByUserId));

        var lineList = ValidateAndCopyLines(id, lines, requireMinimumForPosting: false);
        var (totalDebit, totalCredit) = ComputeTotals(lineList);

        return new JournalEntry(
            id,
            entryNumber: null,
            entryDate,
            entryDate.Year,
            accountingPeriodId,
            JournalEntryType.Manual,
            JournalEntryStatus.Draft,
            normalizedDescription,
            normalizedNotes,
            totalDebit,
            totalCredit,
            sourceModule: null,
            sourceDocumentType: null,
            sourceDocumentId: null,
            sourceDocumentNumber: null,
            postingKey: null,
            referenceJournalEntryId: null,
            DiscountPostingRole.None,
            isReversal: false,
            reversalOfJournalEntryId: null,
            reversalReason: null,
            createdAtUtc,
            normalizedUserId,
            postedAtUtc: null,
            postedByUserId: null,
            lineList);
    }

    public void UpdateDraft(
        DateOnly entryDate,
        Guid accountingPeriodId,
        string description,
        IEnumerable<JournalEntryLine> lines,
        string? notes = null)
    {
        EnsureEditableManualDraft();
        ValidateEntryDateAndPeriod(entryDate, accountingPeriodId);
        var normalizedDescription = ValidateRequiredText(description, DescriptionMaxLength, nameof(description));
        var normalizedNotes = NormalizeOptionalText(notes, NotesMaxLength, nameof(notes));

        var lineList = ValidateAndCopyLines(Id, lines, requireMinimumForPosting: false);
        var (totalDebit, totalCredit) = ComputeTotals(lineList);

        EntryDate = entryDate;
        FiscalYear = entryDate.Year;
        AccountingPeriodId = accountingPeriodId;
        Description = normalizedDescription;
        Notes = normalizedNotes;
        _lines.Clear();
        _lines.AddRange(lineList);
        TotalDebit = totalDebit;
        TotalCredit = totalCredit;
    }

    public void Post(string entryNumber, DateTimeOffset postedAtUtc, string postedByUserId)
    {
        EnsureEditableManualDraft();
        var normalizedEntryNumber = ValidateRequiredText(entryNumber, EntryNumberMaxLength, nameof(entryNumber));
        var normalizedUserId = ValidateRequiredText(postedByUserId, UserIdMaxLength, nameof(postedByUserId));

        EnsureBalancedForPosting(_lines, TotalDebit, TotalCredit);

        EntryNumber = normalizedEntryNumber;
        Status = JournalEntryStatus.Posted;
        PostedAtUtc = postedAtUtc;
        PostedByUserId = normalizedUserId;
    }

    public void CancelDraft(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureEditableManualDraft();
        var normalizedUserId = ValidateRequiredText(cancelledByUserId, UserIdMaxLength, nameof(cancelledByUserId));

        Status = JournalEntryStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledByUserId = normalizedUserId;
    }

    public static JournalEntry CreatePostedAutomatic(
        Guid id,
        string entryNumber,
        DateOnly entryDate,
        Guid accountingPeriodId,
        JournalEntryType entryType,
        string description,
        string sourceModule,
        string sourceDocumentType,
        Guid? sourceDocumentId,
        string? sourceDocumentNumber,
        string postingKey,
        DateTimeOffset postedAtUtc,
        string postedByUserId,
        IEnumerable<JournalEntryLine> lines,
        Guid? referenceJournalEntryId = null,
        DiscountPostingRole discountPostingRole = DiscountPostingRole.None,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(id));
        }

        if (entryType is not (JournalEntryType.Automatic or JournalEntryType.OpeningBalance or JournalEntryType.Closing))
        {
            throw new ArgumentOutOfRangeException(
                nameof(entryType),
                "System posted entries must have entry type Automatic, OpeningBalance, or Closing.");
        }

        if (!Enum.IsDefined(discountPostingRole))
        {
            throw new ArgumentOutOfRangeException(nameof(discountPostingRole), "Invalid discount posting role.");
        }

        ValidateEntryDateAndPeriod(entryDate, accountingPeriodId);
        var normalizedEntryNumber = ValidateRequiredText(entryNumber, EntryNumberMaxLength, nameof(entryNumber));
        var normalizedDescription = ValidateRequiredText(description, DescriptionMaxLength, nameof(description));
        var normalizedNotes = NormalizeOptionalText(notes, NotesMaxLength, nameof(notes));
        var normalizedSourceModule = ValidateRequiredText(sourceModule, SourceModuleMaxLength, nameof(sourceModule));
        var normalizedSourceDocType = ValidateRequiredText(sourceDocumentType, SourceDocumentTypeMaxLength, nameof(sourceDocumentType));
        var normalizedSourceDocNumber = NormalizeOptionalText(sourceDocumentNumber, SourceDocumentNumberMaxLength, nameof(sourceDocumentNumber));
        var normalizedPostingKey = ValidateRequiredText(postingKey, PostingKeyMaxLength, nameof(postingKey));
        var normalizedUserId = ValidateRequiredText(postedByUserId, UserIdMaxLength, nameof(postedByUserId));

        if (sourceDocumentId.HasValue && sourceDocumentId.Value == Guid.Empty)
        {
            throw new ArgumentException("Source document ID cannot be empty when supplied.", nameof(sourceDocumentId));
        }

        if (referenceJournalEntryId.HasValue && referenceJournalEntryId.Value == Guid.Empty)
        {
            throw new ArgumentException("Reference journal entry ID cannot be empty when supplied.", nameof(referenceJournalEntryId));
        }

        var lineList = ValidateAndCopyLines(id, lines, requireMinimumForPosting: true);
        var (totalDebit, totalCredit) = ComputeTotals(lineList);
        EnsureBalancedForPosting(lineList, totalDebit, totalCredit);

        return new JournalEntry(
            id,
            normalizedEntryNumber,
            entryDate,
            entryDate.Year,
            accountingPeriodId,
            entryType,
            JournalEntryStatus.Posted,
            normalizedDescription,
            normalizedNotes,
            totalDebit,
            totalCredit,
            normalizedSourceModule,
            normalizedSourceDocType,
            sourceDocumentId,
            normalizedSourceDocNumber,
            normalizedPostingKey,
            referenceJournalEntryId,
            discountPostingRole,
            isReversal: false,
            reversalOfJournalEntryId: null,
            reversalReason: null,
            createdAtUtc: postedAtUtc,
            createdByUserId: normalizedUserId,
            postedAtUtc,
            postedByUserId: normalizedUserId,
            lineList);
    }

    public static JournalEntry CreatePostedReversal(
        Guid id,
        JournalEntry originalEntry,
        string entryNumber,
        DateOnly reversalDate,
        Guid reversalAccountingPeriodId,
        string reversalReason,
        DateTimeOffset postedAtUtc,
        string postedByUserId,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(originalEntry);

        if (originalEntry.Status != JournalEntryStatus.Posted)
        {
            throw new InvalidOperationException("Only posted journal entries can be reversed.");
        }

        if (originalEntry.IsReversal)
        {
            throw new InvalidOperationException("A reversal journal entry cannot be reversed again.");
        }

        ValidateEntryDateAndPeriod(reversalDate, reversalAccountingPeriodId);
        var normalizedEntryNumber = ValidateRequiredText(entryNumber, EntryNumberMaxLength, nameof(entryNumber));
        var normalizedReason = ValidateRequiredText(reversalReason, ReversalReasonMaxLength, nameof(reversalReason));
        var normalizedNotes = NormalizeOptionalText(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = ValidateRequiredText(postedByUserId, UserIdMaxLength, nameof(postedByUserId));

        var reversedLines = originalEntry._lines
            .OrderBy(line => line.LineNumber)
            .Select((line, index) => line.CreateReversed(id, index + 1))
            .ToList();

        var (totalDebit, totalCredit) = ComputeTotals(reversedLines);
        EnsureBalancedForPosting(reversedLines, totalDebit, totalCredit);

        var description = $"Reversal of {originalEntry.EntryNumber}: {normalizedReason}";
        if (description.Length > DescriptionMaxLength)
        {
            description = description[..DescriptionMaxLength];
        }

        return new JournalEntry(
            id,
            normalizedEntryNumber,
            reversalDate,
            reversalDate.Year,
            reversalAccountingPeriodId,
            JournalEntryType.Reversal,
            JournalEntryStatus.Posted,
            description,
            normalizedNotes,
            totalDebit,
            totalCredit,
            originalEntry.SourceModule,
            originalEntry.SourceDocumentType,
            originalEntry.SourceDocumentId,
            originalEntry.SourceDocumentNumber,
            postingKey: originalEntry.PostingKey is null ? null : $"{originalEntry.PostingKey}:Reversal",
            referenceJournalEntryId: originalEntry.Id,
            originalEntry.DiscountPostingRole is DiscountPostingRole.Recognition or DiscountPostingRole.Reversal
                ? DiscountPostingRole.Reversal
                : DiscountPostingRole.None,
            isReversal: true,
            reversalOfJournalEntryId: originalEntry.Id,
            reversalReason: normalizedReason,
            createdAtUtc: postedAtUtc,
            createdByUserId: normalizedUserId,
            postedAtUtc,
            postedByUserId: normalizedUserId,
            reversedLines);
    }

    private void EnsureEditableManualDraft()
    {
        if (Status == JournalEntryStatus.Posted)
        {
            throw new InvalidOperationException("Posted journal entries are immutable and cannot be modified or cancelled.");
        }

        if (Status == JournalEntryStatus.Cancelled)
        {
            throw new InvalidOperationException("Cancelled journal entries cannot be modified.");
        }

        if (EntryType != JournalEntryType.Manual)
        {
            throw new InvalidOperationException("Only manual draft journal entries can be edited or cancelled.");
        }
    }

    private static void ValidateEntryDateAndPeriod(DateOnly entryDate, Guid accountingPeriodId)
    {
        if (entryDate == default)
        {
            throw new ArgumentException("Entry date is required.", nameof(entryDate));
        }

        if (entryDate.Year < AccountingPeriod.MinFiscalYear || entryDate.Year > AccountingPeriod.MaxFiscalYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(entryDate),
                $"Entry date year must be between {AccountingPeriod.MinFiscalYear} and {AccountingPeriod.MaxFiscalYear}.");
        }

        if (accountingPeriodId == Guid.Empty)
        {
            throw new ArgumentException("Accounting Period ID cannot be empty.", nameof(accountingPeriodId));
        }
    }

    private static List<JournalEntryLine> ValidateAndCopyLines(
        Guid journalEntryId,
        IEnumerable<JournalEntryLine> lines,
        bool requireMinimumForPosting)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var list = lines.ToList();

        if (requireMinimumForPosting && list.Count < 2)
        {
            throw new InvalidOperationException("A posted journal entry must contain at least two lines.");
        }

        var seenLineNumbers = new HashSet<int>();
        foreach (var line in list)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.JournalEntryId != journalEntryId)
            {
                throw new InvalidOperationException("Journal entry line does not belong to this journal entry.");
            }

            if (!seenLineNumbers.Add(line.LineNumber))
            {
                throw new InvalidOperationException($"Duplicate line number {line.LineNumber} in journal entry.");
            }
        }

        return list.OrderBy(line => line.LineNumber).ToList();
    }

    private static (decimal TotalDebit, decimal TotalCredit) ComputeTotals(IReadOnlyCollection<JournalEntryLine> lines)
    {
        decimal totalDebit = 0m;
        decimal totalCredit = 0m;

        foreach (var line in lines)
        {
            totalDebit += line.Debit;
            totalCredit += line.Credit;
        }

        totalDebit = MoneyValidation.Round2(totalDebit);
        totalCredit = MoneyValidation.Round2(totalCredit);

        if (totalDebit > MoneyValidation.MaxValue || totalCredit > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(lines), "Journal entry total exceeds maximum decimal(18,2) value.");
        }

        return (totalDebit, totalCredit);
    }

    private static void EnsureBalancedForPosting(
        IReadOnlyCollection<JournalEntryLine> lines,
        decimal totalDebit,
        decimal totalCredit)
    {
        if (lines.Count < 2)
        {
            throw new InvalidOperationException("A posted journal entry must contain at least two lines.");
        }

        if (totalDebit <= 0m || totalCredit <= 0m)
        {
            throw new InvalidOperationException("A posted journal entry must have positive debit and credit totals.");
        }

        if (totalDebit != totalCredit)
        {
            throw new InvalidOperationException(
                $"Journal entry is unbalanced. Total Debit ({totalDebit:F2}) must equal Total Credit ({totalCredit:F2}).");
        }
    }

    private static string ValidateRequiredText(string value, int maxLength, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"{paramName} cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalText(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"{paramName} cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
