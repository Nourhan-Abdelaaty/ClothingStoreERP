using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Accounting;

public sealed class JournalEntryLine
{
    public const int AccountCodeSnapshotMaxLength = Account.CodeMaxLength;
    public const int AccountNameSnapshotMaxLength = Account.NameMaxLength;
    public const int DescriptionMaxLength = 500;
    public const int TaxCodeMaxLength = 30;

    private JournalEntryLine()
    {
        AccountCodeSnapshot = null!;
        AccountNameSnapshot = null!;
    }

    private JournalEntryLine(
        Guid id,
        Guid journalEntryId,
        int lineNumber,
        Guid accountId,
        string accountCodeSnapshot,
        string accountNameSnapshot,
        decimal debit,
        decimal credit,
        string? description,
        Guid? customerId,
        Guid? supplierId,
        decimal? taxAmount,
        string? taxCode)
    {
        Id = id;
        JournalEntryId = journalEntryId;
        LineNumber = lineNumber;
        AccountId = accountId;
        AccountCodeSnapshot = accountCodeSnapshot;
        AccountNameSnapshot = accountNameSnapshot;
        Debit = debit;
        Credit = credit;
        Description = description;
        CustomerId = customerId;
        SupplierId = supplierId;
        TaxAmount = taxAmount;
        TaxCode = taxCode;
    }

    public Guid Id { get; private set; }

    public Guid JournalEntryId { get; private set; }

    public int LineNumber { get; private set; }

    public Guid AccountId { get; private set; }

    public string AccountCodeSnapshot { get; private set; }

    public string AccountNameSnapshot { get; private set; }

    public decimal Debit { get; private set; }

    public decimal Credit { get; private set; }

    public string? Description { get; private set; }

    public Guid? CustomerId { get; private set; }

    public Guid? SupplierId { get; private set; }

    /// <summary>
    /// Reserved for future VAT support (unused in V1).
    /// </summary>
    public decimal? TaxAmount { get; private set; }

    /// <summary>
    /// Reserved for future VAT support (unused in V1).
    /// </summary>
    public string? TaxCode { get; private set; }

    public static JournalEntryLine Create(
        Guid journalEntryId,
        int lineNumber,
        Guid accountId,
        string accountCodeSnapshot,
        string accountNameSnapshot,
        decimal debit,
        decimal credit,
        string? description = null,
        Guid? customerId = null,
        Guid? supplierId = null,
        decimal? taxAmount = null,
        string? taxCode = null)
    {
        if (journalEntryId == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(journalEntryId));
        }

        if (lineNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(lineNumber), "Line number must be at least 1.");
        }

        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Account ID cannot be empty.", nameof(accountId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(accountCodeSnapshot);
        var trimmedCode = accountCodeSnapshot.Trim();
        if (trimmedCode.Length > AccountCodeSnapshotMaxLength)
        {
            throw new ArgumentException(
                $"Account code snapshot cannot exceed {AccountCodeSnapshotMaxLength} characters.",
                nameof(accountCodeSnapshot));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(accountNameSnapshot);
        var trimmedName = accountNameSnapshot.Trim();
        if (trimmedName.Length > AccountNameSnapshotMaxLength)
        {
            throw new ArgumentException(
                $"Account name snapshot cannot exceed {AccountNameSnapshotMaxLength} characters.",
                nameof(accountNameSnapshot));
        }

        MoneyValidation.EnsureNonNegative(debit, nameof(debit));
        MoneyValidation.EnsureNonNegative(credit, nameof(credit));

        var hasDebit = debit > 0m;
        var hasCredit = credit > 0m;
        if (hasDebit == hasCredit)
        {
            throw new ArgumentException(
                "Each journal entry line must have either a positive debit or a positive credit, never both or neither.");
        }

        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be empty when supplied.", nameof(customerId));
        }

        if (supplierId.HasValue && supplierId.Value == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty when supplied.", nameof(supplierId));
        }

        if (taxAmount.HasValue)
        {
            MoneyValidation.EnsureNonNegative(taxAmount.Value, nameof(taxAmount));
        }

        string? normalizedTaxCode = null;
        if (!string.IsNullOrWhiteSpace(taxCode))
        {
            normalizedTaxCode = taxCode.Trim();
            if (normalizedTaxCode.Length > TaxCodeMaxLength)
            {
                throw new ArgumentException($"Tax code cannot exceed {TaxCodeMaxLength} characters.", nameof(taxCode));
            }
        }

        string? normalizedDescription = null;
        if (!string.IsNullOrWhiteSpace(description))
        {
            normalizedDescription = description.Trim();
            if (normalizedDescription.Length > DescriptionMaxLength)
            {
                throw new ArgumentException(
                    $"Line description cannot exceed {DescriptionMaxLength} characters.",
                    nameof(description));
            }
        }

        return new JournalEntryLine(
            Guid.NewGuid(),
            journalEntryId,
            lineNumber,
            accountId,
            trimmedCode,
            trimmedName,
            debit,
            credit,
            normalizedDescription,
            customerId,
            supplierId,
            taxAmount,
            normalizedTaxCode);
    }

    internal JournalEntryLine CreateReversed(Guid newJournalEntryId, int lineNumber)
    {
        return new JournalEntryLine(
            Guid.NewGuid(),
            newJournalEntryId,
            lineNumber,
            AccountId,
            AccountCodeSnapshot,
            AccountNameSnapshot,
            debit: Credit,
            credit: Debit,
            Description,
            CustomerId,
            SupplierId,
            TaxAmount,
            TaxCode);
    }
}
