using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Accounting;

public sealed class OpeningBalanceRecord
{
    public const int UserIdMaxLength = 450;

    private OpeningBalanceRecord()
    {
        CreatedByUserId = null!;
    }

    private OpeningBalanceRecord(
        Guid id,
        OpeningBalanceSubledgerType subledgerType,
        Guid? referenceEntityId,
        DateOnly cutoverDate,
        Guid journalEntryId,
        decimal amount,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        SubledgerType = subledgerType;
        ReferenceEntityId = referenceEntityId;
        CutoverDate = cutoverDate;
        JournalEntryId = journalEntryId;
        Amount = amount;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public OpeningBalanceSubledgerType SubledgerType { get; private set; }

    public Guid? ReferenceEntityId { get; private set; }

    public DateOnly CutoverDate { get; private set; }

    public Guid JournalEntryId { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public static OpeningBalanceRecord Create(
        Guid id,
        OpeningBalanceSubledgerType subledgerType,
        Guid? referenceEntityId,
        DateOnly cutoverDate,
        Guid journalEntryId,
        decimal amount,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Opening balance record ID cannot be empty.", nameof(id));
        }

        if (!Enum.IsDefined(subledgerType))
        {
            throw new ArgumentOutOfRangeException(nameof(subledgerType), "Invalid opening balance subledger type.");
        }

        if (subledgerType == OpeningBalanceSubledgerType.GeneralLedger)
        {
            if (referenceEntityId.HasValue && referenceEntityId.Value == Guid.Empty)
            {
                throw new ArgumentException("Reference entity ID cannot be empty when supplied.", nameof(referenceEntityId));
            }
        }
        else if (!referenceEntityId.HasValue || referenceEntityId.Value == Guid.Empty)
        {
            throw new ArgumentException(
                $"Reference entity ID is required for {subledgerType} opening balance records.",
                nameof(referenceEntityId));
        }

        if (cutoverDate == default)
        {
            throw new ArgumentException("Cutover date is required.", nameof(cutoverDate));
        }

        if (journalEntryId == Guid.Empty)
        {
            throw new ArgumentException("Journal Entry ID cannot be empty.", nameof(journalEntryId));
        }

        MoneyValidation.EnsureNonNegative(amount, nameof(amount));

        ArgumentException.ThrowIfNullOrWhiteSpace(createdByUserId);
        var trimmedUserId = createdByUserId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(createdByUserId));
        }

        return new OpeningBalanceRecord(
            id,
            subledgerType,
            referenceEntityId,
            cutoverDate,
            journalEntryId,
            amount,
            createdAtUtc,
            trimmedUserId);
    }
}
