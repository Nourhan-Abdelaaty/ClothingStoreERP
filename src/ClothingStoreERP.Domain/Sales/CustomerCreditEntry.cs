using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

/// <summary>
/// Immutable per-customer credit ledger entry (UD-06).
/// Available strictly to registered customers (CustomerId is non-nullable per EC-01).
/// </summary>
public sealed class CustomerCreditEntry
{
    public const int NotesMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private CustomerCreditEntry()
    {
        PerformedByUserId = null!;
    }

    private CustomerCreditEntry(
        Guid id,
        Guid customerId,
        CustomerCreditEntryType entryType,
        CustomerCreditDirection direction,
        decimal amount,
        Guid? salesReturnId,
        Guid? salesPaymentId,
        Guid? salesInvoiceId,
        string? notes,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
    {
        Id = id;
        CustomerId = customerId;
        EntryType = entryType;
        Direction = direction;
        Amount = amount;
        SalesReturnId = salesReturnId;
        SalesPaymentId = salesPaymentId;
        SalesInvoiceId = salesInvoiceId;
        Notes = notes;
        OccurredAtUtc = occurredAtUtc;
        PerformedByUserId = performedByUserId;
    }

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public CustomerCreditEntryType EntryType { get; private set; }

    public CustomerCreditDirection Direction { get; private set; }

    public decimal Amount { get; private set; }

    public Guid? SalesReturnId { get; private set; }

    public Guid? SalesPaymentId { get; private set; }

    public Guid? SalesInvoiceId { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public decimal SignedAmount =>
        Direction == CustomerCreditDirection.Credit ? Amount : -Amount;

    public static CustomerCreditEntry CreateReturnCredit(
        Guid customerId,
        decimal amount,
        Guid salesReturnId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (salesReturnId == Guid.Empty)
        {
            throw new ArgumentException("Sales Return ID cannot be empty.", nameof(salesReturnId));
        }

        return CreateInternal(
            customerId,
            CustomerCreditEntryType.ReturnCredit,
            CustomerCreditDirection.Credit,
            amount,
            salesReturnId,
            salesPaymentId: null,
            salesInvoiceId: null,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static CustomerCreditEntry CreateExchangeCredit(
        Guid customerId,
        decimal amount,
        Guid salesReturnId,
        Guid? exchangeSalesInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (salesReturnId == Guid.Empty)
        {
            throw new ArgumentException("Sales Return ID cannot be empty.", nameof(salesReturnId));
        }

        if (exchangeSalesInvoiceId.HasValue && exchangeSalesInvoiceId.Value == Guid.Empty)
        {
            throw new ArgumentException("Exchange Sales Invoice ID cannot be an empty GUID.", nameof(exchangeSalesInvoiceId));
        }

        return CreateInternal(
            customerId,
            CustomerCreditEntryType.ExchangeCredit,
            CustomerCreditDirection.Credit,
            amount,
            salesReturnId,
            salesPaymentId: null,
            exchangeSalesInvoiceId,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static CustomerCreditEntry CreateOpeningBalance(
        Guid customerId,
        CustomerCreditDirection direction,
        decimal amount,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        return CreateInternal(
            customerId,
            CustomerCreditEntryType.OpeningBalance,
            direction,
            amount,
            salesReturnId: null,
            salesPaymentId: null,
            salesInvoiceId: null,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static CustomerCreditEntry CreatePaymentUsage(
        Guid customerId,
        decimal amount,
        Guid salesPaymentId,
        Guid salesInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (salesPaymentId == Guid.Empty)
        {
            throw new ArgumentException("Sales Payment ID cannot be empty.", nameof(salesPaymentId));
        }

        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        return CreateInternal(
            customerId,
            CustomerCreditEntryType.PaymentUsage,
            CustomerCreditDirection.Debit,
            amount,
            salesReturnId: null,
            salesPaymentId,
            salesInvoiceId,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static CustomerCreditEntry CreatePaymentVoidReversal(
        Guid customerId,
        decimal amount,
        Guid salesPaymentId,
        Guid salesInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (salesPaymentId == Guid.Empty)
        {
            throw new ArgumentException("Sales Payment ID cannot be empty.", nameof(salesPaymentId));
        }

        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        return CreateInternal(
            customerId,
            CustomerCreditEntryType.PaymentVoidReversal,
            CustomerCreditDirection.Credit,
            amount,
            salesReturnId: null,
            salesPaymentId,
            salesInvoiceId,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    private static CustomerCreditEntry CreateInternal(
        Guid customerId,
        CustomerCreditEntryType entryType,
        CustomerCreditDirection direction,
        decimal amount,
        Guid? salesReturnId,
        Guid? salesPaymentId,
        Guid? salesInvoiceId,
        string? notes,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be empty. Customer Credit is only available for registered customers.", nameof(customerId));
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(performedByUserId));
        }

        return new CustomerCreditEntry(
            Guid.NewGuid(),
            customerId,
            entryType,
            direction,
            amount,
            salesReturnId,
            salesPaymentId,
            salesInvoiceId,
            normalizedNotes,
            occurredAtUtc,
            trimmedUserId);
    }
}
