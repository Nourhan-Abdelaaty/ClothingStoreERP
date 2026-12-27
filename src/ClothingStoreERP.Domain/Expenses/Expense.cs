using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Expenses;

public sealed class Expense
{
    public const string DefaultCurrency = "EGP";
    public const string ExpenseNumberPrefix = "EXP";

    public const int ExpenseNumberMaxLength = 50;
    public const int CurrencyMaxLength = 3;
    public const int PayeeMaxLength = 200;
    public const int DescriptionMaxLength = 500;
    public const int ReferenceNumberMaxLength = 100;
    public const int NotesMaxLength = 1000;
    public const int VoidReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private Expense()
    {
        ExpenseNumber = null!;
        Currency = DefaultCurrency;
        Description = null!;
        CreatedByUserId = null!;
    }

    private Expense(
        Guid id,
        string expenseNumber,
        DateOnly expenseDate,
        Guid expenseAccountId,
        decimal amount,
        ExpensePaymentMethod paymentMethod,
        string? payee,
        string description,
        string? referenceNumber,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        ExpenseNumber = expenseNumber;
        ExpenseDate = expenseDate;
        ExpenseAccountId = expenseAccountId;
        Amount = amount;
        Currency = DefaultCurrency;
        PaymentMethod = paymentMethod;
        Status = ExpenseStatus.Posted;
        Payee = payee;
        Description = description;
        ReferenceNumber = referenceNumber;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public string ExpenseNumber { get; private set; }

    public DateOnly ExpenseDate { get; private set; }

    public Guid ExpenseAccountId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public ExpensePaymentMethod PaymentMethod { get; private set; }

    public ExpenseStatus Status { get; private set; }

    public string? Payee { get; private set; }

    public string Description { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public Guid? JournalEntryId { get; private set; }

    public Guid? ReversalJournalEntryId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public string? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public static string GenerateExpenseNumber(Guid expenseId, DateTimeOffset timestampUtc)
    {
        if (expenseId == Guid.Empty)
        {
            throw new ArgumentException("Expense ID cannot be empty.", nameof(expenseId));
        }

        return $"{ExpenseNumberPrefix}-{timestampUtc:yyyyMMdd}-{expenseId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static Expense Create(
        Guid id,
        string expenseNumber,
        DateOnly expenseDate,
        Guid expenseAccountId,
        decimal amount,
        ExpensePaymentMethod paymentMethod,
        string description,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        string? payee = null,
        string? referenceNumber = null,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Expense ID cannot be empty.", nameof(id));
        }

        if (expenseDate == default)
        {
            throw new ArgumentException("Expense date is required.", nameof(expenseDate));
        }

        if (expenseAccountId == Guid.Empty)
        {
            throw new ArgumentException("Expense account ID cannot be empty.", nameof(expenseAccountId));
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        if (!Enum.IsDefined(paymentMethod))
        {
            throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Invalid payment method.");
        }

        return new Expense(
            id,
            NormalizeRequired(expenseNumber, ExpenseNumberMaxLength, nameof(expenseNumber)),
            expenseDate,
            expenseAccountId,
            MoneyValidation.Round2(amount),
            paymentMethod,
            NormalizeOptional(payee, PayeeMaxLength, nameof(payee)),
            NormalizeRequired(description, DescriptionMaxLength, nameof(description)),
            NormalizeOptional(referenceNumber, ReferenceNumberMaxLength, nameof(referenceNumber)),
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            createdAtUtc,
            NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId)));
    }

    public void AttachJournalEntry(Guid journalEntryId)
    {
        if (journalEntryId == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(journalEntryId));
        }

        if (JournalEntryId.HasValue)
        {
            throw new InvalidOperationException("A journal entry is already attached to this expense.");
        }

        JournalEntryId = journalEntryId;
    }

    public void Void(
        string reason,
        DateTimeOffset voidedAtUtc,
        string voidedByUserId,
        Guid? reversalJournalEntryId = null)
    {
        if (Status == ExpenseStatus.Voided)
        {
            throw new InvalidOperationException("Expense is already voided.");
        }

        if (reversalJournalEntryId.HasValue && reversalJournalEntryId.Value == Guid.Empty)
        {
            throw new ArgumentException("Reversal Journal Entry ID cannot be empty when provided.", nameof(reversalJournalEntryId));
        }

        VoidReason = NormalizeRequired(reason, VoidReasonMaxLength, nameof(reason));
        VoidedByUserId = NormalizeRequired(voidedByUserId, UserIdMaxLength, nameof(voidedByUserId));
        VoidedAtUtc = voidedAtUtc;
        ReversalJournalEntryId = reversalJournalEntryId;
        Status = ExpenseStatus.Voided;
    }

    private static string NormalizeRequired(string value, int maxLength, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
